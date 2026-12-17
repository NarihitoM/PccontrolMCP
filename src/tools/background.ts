import type { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { respond } from "../lib/tool.js";
import {
  bgClick,
  bgDrag,
  bgMoveMouse,
  bgPressCombo,
  bgReadUi,
  bgScreenshot,
  bgScroll,
  bgTapElement,
  bgTypeElement,
  bgTypeText,
  formatBgElements,
} from "../services/background.js";
import { windowLabel } from "../services/windows.js";

const DEFAULT_MAX_SIDE = 1280;
const DEFAULT_MAX_ELEMENTS = 150;

const query = z.string().max(200).optional().describe("Part of the window title or app name, e.g. chrome, notepad");
const handle = z.number().int().optional().describe("Exact window handle from list_windows");
const coordinate = z.number().int().min(-20_000).max(40_000).describe("Window-relative pixel coordinate");
const button = z.enum(["left", "right", "middle"]).default("left");

export function registerBackgroundTools(server: McpServer): void {
  server.registerTool(
    "bg_get_ui",
    {
      title: "Background read UI",
      description:
        "Read a background window's elements without focusing it or moving the cursor. Returns window-relative coordinates and element indices for bg_tap_element, bg_type_text, and bg_click.",
      inputSchema: {
        query,
        handle,
        maxElements: z.number().int().min(10).max(1000).default(DEFAULT_MAX_ELEMENTS),
      },
      annotations: { readOnlyHint: true },
    },
    ({ query, handle, maxElements }) =>
      respond(async () => formatBgElements(await bgReadUi({ query, handle }, maxElements))),
  );

  server.registerTool(
    "bg_screenshot",
    {
      title: "Background screenshot",
      description:
        "Capture a screenshot of a specific window in the background (even if covered by other windows) without focusing it. The window must not be minimized. Returns window-relative coordinate conversion for bg_click.",
      inputSchema: {
        query,
        handle,
        maxSide: z
          .number()
          .int()
          .min(320)
          .max(4096)
          .default(DEFAULT_MAX_SIDE)
          .describe("Longest side of the returned image in pixels"),
      },
      annotations: { readOnlyHint: true },
    },
    ({ query, handle, maxSide }) => respond(() => bgScreenshot({ query, handle }, maxSide)),
  );

  server.registerTool(
    "bg_tap_element",
    {
      title: "Background click element",
      description:
        "Interact with an element by its index from the last bg_get_ui call without moving the mouse cursor or stealing focus. Uses UI Automation patterns when available, otherwise posts background mouse messages.",
      inputSchema: {
        index: z.number().int().min(0).max(10_000),
        button,
        double: z.boolean().default(false),
      },
    },
    ({ index, button, double }) =>
      respond(async () => {
        const { label, method } = await bgTapElement(index, button, double ? 2 : 1);
        const verb = method === "message" ? (double ? "Background double-clicked" : "Background clicked") : `Background ${method}d`;
        return `${verb} [${index}] ${label}`;
      }),
  );

  server.registerTool(
    "bg_click",
    {
      title: "Background click",
      description:
        "Send a background mouse click at window-relative x,y to a specific window without moving the real cursor or stealing focus.",
      inputSchema: {
        query,
        handle,
        x: coordinate,
        y: coordinate,
        button,
        double: z.boolean().default(false),
      },
    },
    ({ query, handle, x, y, button, double }) =>
      respond(async () => {
        const window = await bgClick({ query, handle }, x, y, button, double ? 2 : 1);
        return `${double ? "Background double-clicked" : "Background clicked"} ${button} at (${x},${y}) in ${windowLabel(window)}`;
      }),
  );

  server.registerTool(
    "bg_move_mouse",
    {
      title: "Background move mouse",
      description:
        "Send a background mouse-move (hover) message to window-relative x,y in a specific window without moving the real cursor.",
      inputSchema: {
        query,
        handle,
        x: coordinate,
        y: coordinate,
      },
    },
    ({ query, handle, x, y }) =>
      respond(async () => {
        const window = await bgMoveMouse({ query, handle }, x, y);
        return `Background hovered at (${x},${y}) in ${windowLabel(window)}`;
      }),
  );

  server.registerTool(
    "bg_drag",
    {
      title: "Background drag",
      description:
        "Send a background drag from window-relative (x1,y1) to (x2,y2) in a specific window without moving the real cursor or stealing focus.",
      inputSchema: {
        query,
        handle,
        x1: coordinate,
        y1: coordinate,
        x2: coordinate,
        y2: coordinate,
        durationMs: z.number().int().min(50).max(5000).default(400),
        button,
      },
    },
    ({ query, handle, x1, y1, x2, y2, durationMs, button }) =>
      respond(async () => {
        const window = await bgDrag({ query, handle }, x1, y1, x2, y2, durationMs, button);
        return `Background dragged ${button} from (${x1},${y1}) -> (${x2},${y2}) in ${windowLabel(window)}`;
      }),
  );

  server.registerTool(
    "bg_scroll",
    {
      title: "Background scroll",
      description:
        "Send a background mouse wheel scroll to a specific window without moving the real cursor or stealing focus. Give window-relative x,y to scroll over a specific spot (defaults to window center).",
      inputSchema: {
        query,
        handle,
        direction: z.enum(["up", "down", "left", "right"]),
        amount: z.number().int().min(1).max(50).default(3).describe("Wheel notches"),
        x: coordinate.optional(),
        y: coordinate.optional(),
      },
    },
    ({ query, handle, direction, amount, x, y }) =>
      respond(async () => {
        const window = await bgScroll({ query, handle }, direction, amount, x, y);
        return `Background scrolled ${direction} ${amount} in ${windowLabel(window)}`;
      }),
  );

  server.registerTool(
    "bg_type_text",
    {
      title: "Background type text",
      description:
        "Type text into a background window without stealing focus or touching the real keyboard. Give index from bg_get_ui to set an element directly via UI Automation (preferred), or give query/handle (and optional window-relative x,y) to post character messages.",
      inputSchema: {
        text: z.string().max(10_000),
        index: z.number().int().min(0).max(10_000).optional().describe("Element index from bg_get_ui"),
        query,
        handle,
        x: coordinate.optional(),
        y: coordinate.optional(),
        clear: z.boolean().default(false),
      },
    },
    ({ text, index, query, handle, x, y, clear }) =>
      respond(async () => {
        if (index !== undefined) {
          const { label, method } = await bgTypeElement(index, text, clear);
          return `Background typed ${text.length} characters into [${index}] ${label} (${method})`;
        }
        const window = await bgTypeText({ query, handle }, text, clear, x, y);
        return `Background typed ${text.length} characters into ${windowLabel(window)}`;
      }),
  );

  server.registerTool(
    "bg_press_key",
    {
      title: "Background press key",
      description:
        "Send a key or shortcut (e.g. enter, esc, tab, ctrl+a, f5) to a background window without stealing focus or interfering with the user's keyboard.",
      inputSchema: {
        query,
        handle,
        keys: z.string().min(1).max(100),
        repeat: z.number().int().min(1).max(50).default(1),
        x: coordinate.optional(),
        y: coordinate.optional(),
      },
    },
    ({ query, handle, keys, repeat, x, y }) =>
      respond(async () => {
        const window = await bgPressCombo({ query, handle }, keys, repeat, x, y);
        return `Background pressed ${keys}${repeat > 1 ? ` x${repeat}` : ""} in ${windowLabel(window)}`;
      }),
  );
}
