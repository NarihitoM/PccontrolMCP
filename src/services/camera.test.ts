import assert from "node:assert/strict";
import { test } from "node:test";
import { describeFrame, formatCameras, motionThreshold } from "./camera.js";

test("formatCameras lists the index, name and side", () => {
  assert.equal(
    formatCameras([
      { index: 0, name: "HD Webcam", side: "front" },
      { index: 1, name: "USB Camera", side: "" },
    ]),
    "[0] HD Webcam (front)\n[1] USB Camera",
  );
});

test("formatCameras explains when there is no camera", () => {
  assert.match(formatCameras([]), /No camera found/);
});

test("describeFrame names the camera and size without click advice", () => {
  const text = describeFrame("HD Webcam", { width: 1280, height: 720, brightness: 120 });
  assert.equal(text, "Photo from HD Webcam (1280x720).");
});

test("describeFrame warns about an almost black picture", () => {
  assert.match(describeFrame("HD Webcam", { width: 1280, height: 720, brightness: 3 }), /almost black/);
});

test("motionThreshold needs less change at higher sensitivity", () => {
  assert.ok(motionThreshold("high") < motionThreshold("medium"));
  assert.ok(motionThreshold("medium") < motionThreshold("low"));
});
