import type { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { respond } from "../lib/tool.js";
import { click, drag, dragEnd, dragMove, dragStart, moveMouse, pressCombo, scroll, typeText } from "../services/input.js";
import { center, elementLabel, findElement, focusElement, invokeElement } from "../services/ui.js";

const MAX_WAIT_MS = 30_000;
const coordinate = z.number().int().min(-20_000).max(40_000);
const button = z.enum(["left", "right", "middle"]).default("left");
const animate = z
  .boolean()
  .default(true)
  .describe("Glide the cursor and type key by key like a person. Set false for instant input.");

export function registerInputTools(server: McpServer): void {
  server.registerTool(
    "click",
    {
      title: "Click",
      description: "Click at x,y screen pixels. Set double for a double-click, button for right/middle click.",
      inputSchema: { x: coordinate, y: coordinate, button, double: z.boolean().default(false), animate },
    },
    ({ x, y, button, double, animate }) =>
      respond(async () => {
        await click(x, y, button, double ? 2 : 1, animate);
        return `${double ? "Double-clicked" : "Clicked"} ${button} at (${x},${y})`;
      }),
  );

  server.registerTool(
    "tap_element",
    {
      title: "Click element",
      description:
        "Click an element by its index from the last get_ui call. A plain left click presses buttons and links directly when possible, otherwise clicks the element's center.",
      inputSchema: { index: z.number().int().min(0).max(10_000), button, double: z.boolean().default(false), animate },
    },
    ({ index, button, double, animate }) =>
      respond(async () => {
        const element = findElement(index);
        const label = elementLabel(element);
        const { x, y } = center(element);
        if (button === "left" && !double) {
          if (animate) await moveMouse(x, y, true);
          if (await invokeElement(index).catch(() => false)) return `Pressed [${index}] ${label}`;
        }
        await click(x, y, button, double ? 2 : 1, animate);
        return `${double ? "Double-clicked" : "Clicked"} [${index}] ${label} at (${x},${y})`;
      }),
  );

  server.registerTool(
    "move_mouse",
    {
      title: "Move mouse",
      description: "Move the mouse pointer to x,y screen pixels without clicking (for hover menus and tooltips).",
      inputSchema: { x: coordinate, y: coordinate, animate },
    },
    ({ x, y, animate }) =>
      respond(async () => {
        await moveMouse(x, y, animate);
        return `Moved mouse to (${x},${y})`;
      }),
  );

  server.registerTool(
    "drag",
    {
      title: "Drag",
      description: "Drag from (x1,y1) to (x2,y2) with real mouse-move events, e.g. to move files, sliders or windows. Use drag_start/drag_move/drag_end when you need to look at the screen mid-drag.",
      inputSchema: {
        x1: coordinate,
        y1: coordinate,
        x2: coordinate,
        y2: coordinate,
        durationMs: z.number().int().min(50).max(5000).default(400),
        button,
        animate,
      },
    },
    ({ x1, y1, x2, y2, durationMs, button, animate }) =>
      respond(async () => {
        await drag(x1, y1, x2, y2, durationMs, button, animate);
        return `Dragged ${button} from (${x1},${y1}) -> (${x2},${y2})`;
      }),
  );

  server.registerTool(
    "drag_start",
    {
      title: "Start drag (grab)",
      description: "Press and hold a mouse button at x,y without releasing. Then call drag_move to reposition (you can screenshot or call get_ui between moves) and drag_end to drop. The button releases automatically after 5 minutes.",
      inputSchema: { x: coordinate, y: coordinate, button, animate },
    },
    ({ x, y, button, animate }) =>
      respond(async () => {
        await dragStart(x, y, button, animate);
        return `Holding ${button} at (${x},${y}). Use drag_move, then drag_end to release.`;
      }),
  );

  server.registerTool(
    "drag_move",
    {
      title: "Move while dragging",
      description: "Move the cursor to x,y while a mouse button is held after drag_start. Sends real mouse-move events so apps that track grabbing respond.",
      inputSchema: { x: coordinate, y: coordinate, animate },
    },
    ({ x, y, animate }) =>
      respond(async () => {
        await dragMove(x, y, animate);
        return `Dragged to (${x},${y}), button still held`;
      }),
  );

  server.registerTool(
    "drag_end",
    {
      title: "End drag (drop)",
      description: "Release the mouse button held by drag_start.",
      inputSchema: {},
      annotations: { readOnlyHint: false },
    },
    () =>
      respond(async () => {
        await dragEnd();
        return "Released the held mouse button";
      }),
  );

  server.registerTool(
    "scroll",
    {
      title: "Scroll",
      description: "Scroll the mouse wheel. Give x,y to scroll over a specific spot first.",
      inputSchema: {
        direction: z.enum(["up", "down", "left", "right"]),
        amount: z.number().int().min(1).max(50).default(3).describe("Wheel notches"),
        x: coordinate.optional(),
        y: coordinate.optional(),
        animate,
      },
    },
    ({ direction, amount, x, y, animate }) =>
      respond(async () => {
        await scroll(direction, amount, x, y, animate);
        return `Scrolled ${direction} ${amount}`;
      }),
  );

  server.registerTool(
    "type_text",
    {
      title: "Type text",
      description:
        "Type text into the focused field (any language, emoji, new lines). Give index to focus a get_ui element first, and clear to replace what is already there.",
      inputSchema: {
        text: z.string().max(10_000),
        index: z.number().int().min(0).max(10_000).optional(),
        clear: z.boolean().default(false),
        animate,
      },
    },
    ({ text, index, clear, animate }) =>
      respond(async () => {
        if (index !== undefined) {
          findElement(index);
          await focusElement(index);
        }
        if (clear) {
          await pressCombo("ctrl+a", 1, animate);
          await pressCombo("delete", 1, animate);
        }
        await typeText(text, animate);
        return `Typed ${text.length} characters`;
      }),
  );

  server.registerTool(
    "press_key",
    {
      title: "Press key",
      description:
        "Press a key or shortcut, e.g. enter, esc, tab, ctrl+c, ctrl+shift+esc, alt+tab, alt+f4, win+d, win+e, f5. Join keys with +.",
      inputSchema: {
        keys: z.string().min(1).max(100),
        repeat: z.number().int().min(1).max(50).default(1),
        animate,
      },
    },
    ({ keys, repeat, animate }) =>
      respond(async () => {
        await pressCombo(keys, repeat, animate);
        return `Pressed ${keys}${repeat > 1 ? ` x${repeat}` : ""}`;
      }),
  );

  server.registerTool(
    "wait",
    {
      title: "Wait",
      description: "Wait for the screen to settle, e.g. after opening an app or loading a page.",
      inputSchema: { ms: z.number().int().min(0).max(MAX_WAIT_MS).default(1000) },
      annotations: { readOnlyHint: true },
    },
    ({ ms }) =>
      respond(async () => {
        await new Promise((resolve) => setTimeout(resolve, ms));
        return `Waited ${ms}ms`;
      }),
  );
}
