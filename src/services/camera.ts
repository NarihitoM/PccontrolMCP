import type { CallToolResult } from "@modelcontextprotocol/sdk/types.js";
import { z } from "zod";
import { callBridge, stopBridge } from "../lib/powershell.js";

const OPEN_TIMEOUT_MS = 45_000;
const FRAME_TIMEOUT_MS = 20_000;
const MOTION_SLICE_MS = 500;
const MAX_BASE64_LENGTH = 700 * 1024;
const DARK_BRIGHTNESS = 8;

const MOTION_THRESHOLDS = { low: 15, medium: 4, high: 2 };

const cameraSchema = z.object({ index: z.number(), name: z.string(), side: z.string() });

const frameSchema = z.object({
  data: z.string(),
  format: z.enum(["png", "jpeg"]),
  width: z.number(),
  height: z.number(),
  brightness: z.number(),
});

export type Camera = z.infer<typeof cameraSchema>;
export type CameraFrame = z.infer<typeof frameSchema>;
export type Sensitivity = keyof typeof MOTION_THRESHOLDS;

export class CameraError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "CameraError";
  }
}

let busy = false;

export async function listCameras(): Promise<Camera[]> {
  const { cameras } = await callBridge("list_cameras", {}, z.object({ cameras: z.array(cameraSchema) }));
  return cameras;
}

export function formatCameras(cameras: Camera[]): string {
  if (cameras.length === 0) return "No camera found. Connect a webcam and try again.";
  return cameras.map(({ index, name, side }) => `[${index}] ${name}${side ? ` (${side})` : ""}`).join("\n");
}

export function describeFrame(name: string, frame: Pick<CameraFrame, "width" | "height" | "brightness">): string {
  const text = `Photo from ${name} (${frame.width}x${frame.height}).`;
  return frame.brightness < DARK_BRIGHTNESS
    ? `${text} It is almost black: the room may be dark or the lens may be covered.`
    : text;
}

export function motionThreshold(sensitivity: Sensitivity): number {
  return MOTION_THRESHOLDS[sensitivity];
}

async function closeCamera(): Promise<void> {
  try {
    await callBridge("camera_close", {}, z.object({ done: z.boolean() }));
  } catch {
    stopBridge();
  }
}

async function withCamera<Result>(camera: number, action: (name: string) => Promise<Result>): Promise<Result> {
  if (busy) throw new CameraError("The camera is already in use by another camera tool. Wait for it to finish.");
  busy = true;
  try {
    const { name } = await callBridge("camera_open", { camera }, z.object({ name: z.string() }), OPEN_TIMEOUT_MS);
    try {
      return await action(name);
    } finally {
      await closeCamera();
    }
  } finally {
    busy = false;
  }
}

async function takePhoto(name: string, maxSide: number, note = ""): Promise<CallToolResult> {
  const frame = await callBridge(
    "camera_frame",
    { maxSide, maxBase64: MAX_BASE64_LENGTH },
    frameSchema,
    FRAME_TIMEOUT_MS,
  );
  return {
    content: [
      { type: "image", data: frame.data, mimeType: `image/${frame.format}` },
      { type: "text", text: `${note}${describeFrame(name, frame)}` },
    ],
  };
}

export async function cameraSnapshot(camera: number, maxSide: number): Promise<CallToolResult> {
  return withCamera(camera, (name) => takePhoto(name, maxSide));
}

export async function watchCamera(
  camera: number,
  seconds: number,
  sensitivity: Sensitivity,
  maxSide: number,
  signal: AbortSignal,
): Promise<CallToolResult | string> {
  const deadline = Date.now() + seconds * 1000;
  const threshold = motionThreshold(sensitivity);

  return withCamera(camera, async (name) => {
    do {
      if (signal.aborted) return "Stopped watching.";
      const { moved } = await callBridge(
        "camera_motion",
        { threshold, durationMs: MOTION_SLICE_MS },
        z.object({ moved: z.boolean() }),
      );
      if (moved) return takePhoto(name, maxSide, "Something moved. ");
    } while (Date.now() < deadline);
    return `Nothing moved in front of ${name} for ${seconds} seconds. Call watch_camera again to keep watching.`;
  });
}
