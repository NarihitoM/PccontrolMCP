import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { packageVersion } from "./lib/package.js";
import { registerAppTools } from "./tools/apps.js";
import { registerBackgroundTools } from "./tools/background.js";
import { registerCameraTools } from "./tools/camera.js";
import { registerInputTools } from "./tools/input.js";
import { registerScreenTools } from "./tools/screen.js";
import { registerSystemTools } from "./tools/system.js";
import { registerWindowTools } from "./tools/windows.js";

const INSTRUCTIONS =
  "Controls this Windows PC: screen, mouse, keyboard, windows, apps and system settings. Typical loop: get_ui to read the foreground window, tap_element / type_text / press_key to act, wait briefly, then get_ui again to confirm. Use launch_app or focus_window to bring an app forward first. Use screenshot only when get_ui has no useful elements (games, video, canvas apps), and convert its image coordinates as the reply says before click. Coordinates are physical screen pixels. When the user is actively using the PC or you want to control a window without moving the cursor or stealing focus, use the bg_* tools (list_windows -> bg_get_ui / bg_screenshot -> bg_tap_element / bg_type_text / bg_click / bg_move_mouse / bg_drag / bg_scroll / bg_press_key), which use window-relative coordinates. To see the real world around the PC, use camera_snapshot for one webcam photo or watch_camera to wait until something moves; screenshot only shows the screen.";

export function createServer(): McpServer {
  const server = new McpServer({ name: "pc-control", version: packageVersion() }, { instructions: INSTRUCTIONS });

  registerScreenTools(server);
  registerCameraTools(server);
  registerInputTools(server);
  registerBackgroundTools(server);
  registerWindowTools(server);
  registerAppTools(server);
  registerSystemTools(server);

  return server;
}

export async function startServer(): Promise<void> {
  await createServer().connect(new StdioServerTransport());
}
