import type { CallToolResult } from "@modelcontextprotocol/sdk/types.js";
import { z } from "zod";
import { callBridge } from "../lib/powershell.js";
import { type MouseButton, type ScrollDirection, scrollAmount } from "./input.js";
import { parseCombo } from "./keys.js";
import { center, elementLabel, type UiElement, type UiRead } from "./ui.js";
import { targetArgs, type WindowInfo, type WindowTarget, windowLabel, windowSchema } from "./windows.js";

const READ_TIMEOUT_MS = 30_000;
const SCREENSHOT_TIMEOUT_MS = 20_000;
const TYPE_TIMEOUT_MS = 60_000;
const PRESS_TIMEOUT_MS = 15_000;
const PRESS_REPEAT_MS = 500;
const MAX_BASE64_LENGTH = 700 * 1024;
const MAX_TEXT = 80;

const elementSchema = z.object({
  index: z.number(),
  type: z.string(),
  name: z.string(),
  value: z.string(),
  automationId: z.string(),
  x: z.number(),
  y: z.number(),
  width: z.number(),
  height: z.number(),
  enabled: z.boolean(),
  focused: z.boolean(),
});

const bgReadSchema = z.object({
  window: windowSchema,
  elements: z.array(elementSchema),
  truncated: z.boolean(),
});

const bgCaptureSchema = z.object({
  data: z.string(),
  format: z.enum(["png", "jpeg"]),
  x: z.number(),
  y: z.number(),
  screenWidth: z.number(),
  screenHeight: z.number(),
  width: z.number(),
  height: z.number(),
  window: windowSchema,
});

const windowResultSchema = z.object({ window: windowSchema });
const methodResultSchema = z.object({ method: z.string() });

export type BgCapture = z.infer<typeof bgCaptureSchema>;

let lastBgRead: UiElement[] = [];

export class BackgroundError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "BackgroundError";
  }
}

function shorten(text: string): string {
  const flat = text.replace(/\s+/g, " ").trim();
  return flat.length > MAX_TEXT ? `${flat.slice(0, MAX_TEXT - 3)}...` : flat;
}

export function formatBgElements(read: UiRead): string {
  const header = `Background window ${windowLabel(read.window)} [${read.window.handle}] (window-relative coordinates)`;
  if (read.elements.length === 0) {
    return `${header}\nNo readable elements. Use bg_screenshot to see it.`;
  }

  const lines = read.elements.map((element) => {
    const { x, y } = center(element);
    const parts = [`[${element.index}]`, element.type];
    if (element.name) parts.push(JSON.stringify(shorten(element.name)));
    if (element.value && element.value !== element.name) parts.push(`value=${JSON.stringify(shorten(element.value))}`);
    if (element.automationId) parts.push(`id=${element.automationId}`);
    parts.push(`(${x},${y})`);

    const flags = [!element.enabled && "disabled", element.focused && "focused"].filter(Boolean);
    if (flags.length > 0) parts.push(flags.join(","));
    return parts.join(" ");
  });

  const footer = read.truncated ? "\n(more elements not shown: raise maxElements)" : "";
  return `${header}\n${lines.join("\n")}${footer}`;
}

export function describeBgCapture(capture: BgCapture): string {
  const label = `${windowLabel(capture.window)} [${capture.window.handle}]`;
  if (capture.width === capture.screenWidth) {
    return `Background screenshot of ${label} (${capture.width}x${capture.height}). Image coordinates match bg_click coordinates.`;
  }
  const factor = (capture.screenWidth / capture.width).toFixed(3);
  return `Background screenshot of ${label} (${capture.width}x${capture.height}, scaled from ${capture.screenWidth}x${capture.screenHeight}). Multiply image coordinates by ${factor} for bg_click.`;
}

export async function bgReadUi(target: WindowTarget, maxElements: number): Promise<UiRead> {
  const read = await callBridge(
    "bg_get_ui",
    { ...targetArgs(target), maxElements },
    bgReadSchema,
    READ_TIMEOUT_MS,
  );
  lastBgRead = read.elements;
  return read;
}

export function findBgElement(index: number): UiElement {
  if (lastBgRead.length === 0) throw new BackgroundError("No background window read yet. Call bg_get_ui first.");
  const element = lastBgRead[index];
  if (!element) throw new BackgroundError(`Background element ${index} not found. Call bg_get_ui again to refresh.`);
  return element;
}

export async function bgTapElement(
  index: number,
  button: MouseButton,
  count: number,
): Promise<{ label: string; method: string }> {
  const element = findBgElement(index);
  const { method } = await callBridge("bg_tap_element", { index, button, count }, methodResultSchema);
  return { label: elementLabel(element), method };
}

export async function bgScreenshot(target: WindowTarget, maxSide: number): Promise<CallToolResult> {
  const capture = await callBridge(
    "bg_screenshot",
    { ...targetArgs(target), maxSide, maxBase64: MAX_BASE64_LENGTH },
    bgCaptureSchema,
    SCREENSHOT_TIMEOUT_MS,
  );
  return {
    content: [
      { type: "image", data: capture.data, mimeType: `image/${capture.format}` },
      { type: "text", text: describeBgCapture(capture) },
    ],
  };
}

export async function bgClick(
  target: WindowTarget,
  x: number,
  y: number,
  button: MouseButton,
  count: number,
): Promise<WindowInfo> {
  const { window } = await callBridge(
    "bg_click",
    { ...targetArgs(target), x, y, button, count },
    windowResultSchema,
  );
  return window;
}

export async function bgMoveMouse(target: WindowTarget, x: number, y: number): Promise<WindowInfo> {
  const { window } = await callBridge(
    "bg_move_mouse",
    { ...targetArgs(target), x, y },
    windowResultSchema,
  );
  return window;
}

export async function bgDrag(
  target: WindowTarget,
  x1: number,
  y1: number,
  x2: number,
  y2: number,
  durationMs: number,
  button: MouseButton,
): Promise<WindowInfo> {
  const { window } = await callBridge(
    "bg_drag",
    { ...targetArgs(target), x1, y1, x2, y2, durationMs, button },
    windowResultSchema,
    durationMs + 10_000,
  );
  return window;
}

export async function bgScroll(
  target: WindowTarget,
  direction: ScrollDirection,
  amount: number,
  x?: number,
  y?: number,
): Promise<WindowInfo> {
  const { window } = await callBridge(
    "bg_scroll",
    { ...targetArgs(target), ...scrollAmount(direction, amount), x, y },
    windowResultSchema,
  );
  return window;
}

export async function bgTypeElement(
  index: number,
  text: string,
  clear: boolean,
): Promise<{ label: string; method: string }> {
  const element = findBgElement(index);
  const { method } = await callBridge(
    "bg_type_element",
    { index, text, clear },
    methodResultSchema,
    TYPE_TIMEOUT_MS,
  );
  return { label: elementLabel(element), method };
}

export async function bgTypeText(
  target: WindowTarget,
  text: string,
  clear: boolean,
  x?: number,
  y?: number,
): Promise<WindowInfo> {
  const { window } = await callBridge(
    "bg_type_text",
    { ...targetArgs(target), text, clear, x, y },
    windowResultSchema,
    TYPE_TIMEOUT_MS,
  );
  return window;
}

export async function bgPressCombo(
  target: WindowTarget,
  combo: string,
  repeat: number,
  x?: number,
  y?: number,
): Promise<WindowInfo> {
  const { window } = await callBridge(
    "bg_press_keys",
    { ...targetArgs(target), keys: parseCombo(combo), repeat, x, y },
    windowResultSchema,
    PRESS_TIMEOUT_MS + repeat * PRESS_REPEAT_MS,
  );
  return window;
}
