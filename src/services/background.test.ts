import assert from "node:assert/strict";
import { test } from "node:test";
import {
  BackgroundError,
  type BgCapture,
  describeBgCapture,
  findBgElement,
  formatBgElements,
} from "./background.js";
import type { UiElement, UiRead } from "./ui.js";

const WINDOW = {
  handle: 42,
  title: "Untitled - Notepad",
  process: "notepad",
  x: 100,
  y: 100,
  width: 800,
  height: 600,
  minimized: false,
  maximized: false,
};

function element(overrides: Partial<UiElement>): UiElement {
  return {
    index: 0,
    type: "Button",
    name: "",
    value: "",
    automationId: "",
    x: 10,
    y: 20,
    width: 80,
    height: 30,
    enabled: true,
    focused: false,
    ...overrides,
  };
}

function capture(overrides: Partial<BgCapture>): BgCapture {
  return {
    data: "",
    format: "png",
    x: 0,
    y: 0,
    screenWidth: 800,
    screenHeight: 600,
    width: 800,
    height: 600,
    window: WINDOW,
    ...overrides,
  };
}

test("formatBgElements formats window-relative elements and flags", () => {
  const read: UiRead = {
    window: WINDOW,
    truncated: false,
    elements: [
      element({ index: 0, name: "Save", automationId: "save" }),
      element({ index: 1, type: "Edit", value: "hello", focused: true }),
    ],
  };

  assert.equal(
    formatBgElements(read),
    [
      'Background window "Untitled - Notepad" (notepad) [42] (window-relative coordinates)',
      '[0] Button "Save" id=save (50,35)',
      '[1] Edit value="hello" (50,35) focused',
    ].join("\n"),
  );
});

test("formatBgElements suggests bg_screenshot when empty", () => {
  assert.match(formatBgElements({ window: WINDOW, truncated: false, elements: [] }), /Use bg_screenshot/);
});

test("describeBgCapture reports 1:1 coordinates when unscaled", () => {
  assert.match(describeBgCapture(capture({})), /Image coordinates match bg_click coordinates/);
});

test("describeBgCapture reports scale factor when scaled", () => {
  assert.match(describeBgCapture(capture({ width: 400, height: 300 })), /Multiply image coordinates by 2\.000 for bg_click/);
});

test("findBgElement throws before any bg_get_ui call", () => {
  assert.throws(() => findBgElement(0), BackgroundError);
});
