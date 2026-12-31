import type { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { z } from "zod";
import { confirmed } from "../lib/elicit.js";
import { respond } from "../lib/tool.js";
import { cameraSnapshot, formatCameras, listCameras, watchCamera } from "../services/camera.js";

const DEFAULT_MAX_SIDE = 1280;
const DEFAULT_WATCH_SECONDS = 30;
const MAX_WATCH_SECONDS = 50;
const DECLINED = "The user did not allow the camera.";

const camera = z.number().int().min(0).max(16).default(0).describe("Camera index from list_cameras. Default: the first camera");
const maxSide = z
  .number()
  .int()
  .min(320)
  .max(4096)
  .default(DEFAULT_MAX_SIDE)
  .describe("Longest side of the returned photo in pixels");

export function registerCameraTools(server: McpServer): void {
  let allowed = false;

  async function cameraAllowed(): Promise<boolean> {
    allowed ||= await confirmed(server, "Let the AI use your camera until this session ends? Photos are sent to your AI tool.");
    return allowed;
  }

  server.registerTool(
    "list_cameras",
    {
      title: "List cameras",
      description: "List the connected webcams. Does not turn any camera on.",
      inputSchema: {},
      annotations: { readOnlyHint: true },
    },
    () => respond(async () => formatCameras(await listCameras())),
  );

  server.registerTool(
    "camera_snapshot",
    {
      title: "Camera photo",
      description:
        "Take one photo with the webcam to see the real world in front of the PC (people, objects, the room). The camera turns on for a few seconds, then off. Only use it when the user wants you to look. For the screen use screenshot.",
      inputSchema: { camera, maxSide },
    },
    (args) =>
      respond(async () => ((await cameraAllowed()) ? cameraSnapshot(args.camera, args.maxSide) : DECLINED)),
  );

  server.registerTool(
    "watch_camera",
    {
      title: "Watch camera",
      description:
        "Watch the real world through the webcam and return a photo as soon as something moves, or say that nothing moved. The camera stays on while watching, then turns off. Call it again to keep watching; movement between calls is missed. Only use it when the user wants you to watch.",
      inputSchema: {
        camera,
        seconds: z
          .number()
          .int()
          .min(5)
          .max(MAX_WATCH_SECONDS)
          .default(DEFAULT_WATCH_SECONDS)
          .describe("How long to watch before giving up"),
        sensitivity: z
          .enum(["low", "medium", "high"])
          .default("medium")
          .describe("high reacts to small movements, low only to large ones"),
        maxSide,
      },
    },
    ({ seconds, sensitivity, ...args }, { signal }) =>
      respond(async () =>
        (await cameraAllowed()) ? watchCamera(args.camera, seconds, sensitivity, args.maxSide, signal) : DECLINED,
      ),
  );
}
