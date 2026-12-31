# PC Control MCP

Control your Windows PC from Claude (or any MCP client) by just asking:
"open Spotify and play my liked songs", "turn the volume down to 20", "close all Chrome windows",
"what's on my screen?", "look through my webcam and tell me what you see".

It reads the screen through Windows UI Automation, moves the mouse, types, manages windows and apps,
and changes volume and brightness. Nothing extra to install: it uses the PowerShell and .NET that ship
with Windows. Windows 10 and 11 only.

---

## Quick start (one command)

You need [Node.js 20 or newer](https://nodejs.org).

```
npm install -g pc-mcp-by-narihito
pc-mcp setup
```

Or run it without installing: `npx pc-mcp-by-narihito setup`

The setup:

1. Checks that this PC works with the server (prints battery, CPU and memory to prove it).
2. Adds the `pc` server to every AI tool it finds: Claude Code, Claude Desktop, Cursor, VS Code,
   Windsurf, Gemini CLI, Codex CLI and OpenCode. Your other MCP servers are kept and a `.bak` backup
   is made of each config file.

Restart your AI tool and ask "what windows are open on my PC?".

| Option | What it does |
|--------|--------------|
| `--yes`, `-y` | Add to every AI tool found without asking |
| `--clients cursor,vscode` | Only set up these tools |

---

## Let your AI agent set it up

Paste this into an AI agent that can run terminal commands (Claude Code, Codex CLI, Gemini CLI,
Cursor agent mode, OpenCode):

```
Install the PC control MCP server: run `npm install -g pc-mcp-by-narihito`, then
`pc-mcp setup --yes`. Tell me when it is done so I can restart and try it.
```

---

## Manual setup

```
git clone https://github.com/NarihitoM/PccontrolMCP.git
cd PccontrolMCP
npm install
```

Then add it to your MCP client, using the absolute path to `dist/index.js`:

**Claude Code**

```
claude mcp add pc -s user -- node "C:\path\to\PcMCP\dist\index.js"
```

**Claude Desktop, Cursor, Windsurf, Gemini CLI** (`mcpServers` in the tool's config file)

```json
{
  "mcpServers": {
    "pc": { "command": "node", "args": ["C:\\path\\to\\PcMCP\\dist\\index.js"] }
  }
}
```

**VS Code** (`%APPDATA%\Code\User\mcp.json`)

```json
{
  "servers": {
    "pc": { "type": "stdio", "command": "node", "args": ["C:\\path\\to\\PcMCP\\dist\\index.js"] }
  }
}
```

---

## How it works

The server starts one hidden PowerShell process. PowerShell compiles the C# files in [`bridge/`](bridge)
once (cached in `%LOCALAPPDATA%\pc-mcp`) and then answers requests over stdin/stdout. The C# code calls
standard Windows APIs: `SendInput` for mouse and keyboard, UI Automation to read windows, GDI+ for
screenshots, Core Audio for volume and Windows Media Capture for the webcam. All of it is
plain source you can read in this repo.

Coordinates are physical screen pixels, the same in `get_ui`, `screenshot` and `click`.

Input looks human by default: the cursor glides along a curved path to its target, typing goes key by key
with a natural rhythm, scrolling eases in and out smoothly, and shortcuts press and release one key at a
time. Pass `animate: false` to `click`, `tap_element`, `move_mouse`, `drag`, `scroll`, `type_text` or
`press_key` for instant input.

---

## Tools

| Tool | What it does |
|------|--------------|
| `get_ui` | Read the foreground window (or any window) as a numbered list of elements |
| `screenshot` | Screenshot of all screens or one monitor, scaled down, with click conversion |
| `list_monitors` | Monitors with size and position |
| `list_cameras` | Connected webcams (does not turn them on) |
| `camera_snapshot` | One webcam photo of the real world in front of the PC |
| `watch_camera` | Watch through the webcam for up to 50 seconds and return a photo when something moves |
| `click` | Click at x,y (left, right, middle, double) |
| `tap_element` | Click an element from `get_ui` by index (presses buttons directly when possible) |
| `move_mouse` | Hover at x,y |
| `drag` | Drag from one point to another with real mouse-move events; supports left/right/middle |
| `drag_start` / `drag_move` / `drag_end` | Grab mode: press and hold, move while held (inspect the screen between moves), then drop |
| `scroll` | Mouse wheel up, down, left, right |
| `type_text` | Type any text, optionally into a `get_ui` element and replacing its content |
| `press_key` | Keys and shortcuts: `enter`, `ctrl+c`, `alt+tab`, `win+d`, `ctrl+shift+esc`... |
| `wait` | Wait for the screen to settle |
| `bg_get_ui` | Read a background window's UI elements without focusing it (window-relative coordinates) |
| `bg_screenshot` | Capture a background window even if covered by other windows (must not be minimized) |
| `bg_tap_element` | Interact with a `bg_get_ui` element via UI Automation or background messages without moving the cursor |
| `bg_click` | Background mouse click at window-relative x,y without moving the real cursor or stealing focus |
| `bg_move_mouse` | Background mouse hover at window-relative x,y without moving the real cursor |
| `bg_drag` | Background drag from (x1,y1) to (x2,y2) in window-relative coordinates without moving the cursor |
| `bg_scroll` | Background mouse wheel scroll in a specific window without moving the cursor |
| `bg_type_text` | Type into a background window or `bg_get_ui` element without stealing focus |
| `bg_press_key` | Send a key or shortcut to a background window without stealing focus |
| `list_windows` | Open windows with handle, title, app and position |
| `focus_window` | Bring a window to the front by title, app name or handle |
| `window_action` | Minimize, maximize, restore or close a window |
| `list_apps` | Installed Start menu apps |
| `launch_app` | Open an app by name |
| `open_url` | Open an http(s) link in the default browser |
| `open_path` | Open a file or folder (never runs programs or scripts) |
| `get_volume` / `set_volume` | Speaker volume and mute |
| `media_key` | Play/pause, next, previous, stop, mute, volume up/down |
| `get_brightness` / `set_brightness` | Built-in screen brightness (laptops) |
| `get_clipboard` / `set_clipboard` | Clipboard text |
| `system_info` | Battery, CPU load, memory, OS, uptime |
| `lock_screen` | Lock the PC (asks you first when the client supports it) |
| `sleep_pc` | Put the PC to sleep (asks you first when the client supports it) |

---

## Troubleshooting

- **`get_ui` shows only a few elements in Chrome, VS Code, Discord or other Electron apps.** These apps
  build their accessibility tree on the first request. The server retries once automatically. If it
  is still short, call `get_ui` again or use `screenshot`.
- **Clicks or typing do nothing in one window.** Windows blocks input into apps running as
  administrator (Task Manager, some installers and games) unless your AI tool also runs as administrator.
- **`focus_window` says another window kept the focus.** Windows limits focus stealing. Click the window
  or its taskbar button instead.
- **Brightness is not available.** It only works on built-in laptop screens, not external monitors.
- **The camera is blocked.** Open Settings > Privacy & security > Camera and turn on camera access and
  desktop app access.
- **The camera photo is black or never arrives.** Open the lens cover or privacy switch, and close other
  apps that may be using the camera.
- **The camera tools say they do not work on this PC.** Windows N editions need the Media Feature Pack
  (Settings > Optional features). All other tools keep working without it.
- **The first call takes a few seconds.** The helper compiles once and is cached afterwards; later
  starts take about one second.
- **Antivirus.** All logic is compiled C# from `bridge/`, so Windows Defender does not need to scan a
  large PowerShell script. If your antivirus still blocks it, allow the `%LOCALAPPDATA%\pc-mcp` folder.

---

## Security

- The server talks to your MCP client only on your computer (stdio). It opens no network port and
  sends nothing anywhere. Screenshots and camera photos go to your AI tool, which may send them to its
  AI provider and keep a copy.
- The camera is on only while `camera_snapshot` or `watch_camera` runs. The server does not
  ask before turning it on: your AI tool's own approval settings decide that, so do not auto-approve
  these two tools if you want to be asked each time. It records no sound and saves no photos to disk.
- There is no shell or file-writing tool. `open_path` refuses programs and scripts, and `open_url` only
  opens http and https links.
- `lock_screen`, `sleep_pc` and `window_action` are marked destructive, so clients ask before running them.
- Claude can do anything you can do with a mouse and keyboard. Watch what it does, especially in
  email, banking, payment or admin tools.

---

## Development

```
npm install
npm run build        # compile TypeScript to dist/
npm test             # build and run unit tests
npm run typecheck    # type-check only
npm run inspect      # try the tools in MCP Inspector
```

```
bridge/              C# helper compiled by PowerShell (input, windows, UI Automation, screen, audio, camera)
src/
  index.ts           CLI entry: setup, help, or start the server
  server.ts          MCP server and instructions
  cli/               setup wizard
  lib/               PowerShell bridge, reply protocol, tool helpers
  services/          screen, camera, ui, input, keys, windows, apps, system
  setup/             AI client detection and config writing
  tools/             MCP tool definitions
```
