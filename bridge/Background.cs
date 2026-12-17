using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

public static class PcBackground
{
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct GUITHREADINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public RECT rcCaret;
    }

    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr hWndParent, IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hWnd, ref POINT point);
    [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr hWndParent, POINT point, uint flags);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint threadId, ref GUITHREADINFO info);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);

    const uint CWP_SKIPINVISIBLE = 0x0001;
    const uint CWP_SKIPDISABLED = 0x0002;
    const uint CWP_SKIPTRANSPARENT = 0x0004;
    const uint PW_RENDERFULLCONTENT = 0x00000002;

    const uint WM_MOUSEMOVE = 0x0200;
    const uint WM_LBUTTONDOWN = 0x0201;
    const uint WM_LBUTTONUP = 0x0202;
    const uint WM_LBUTTONDBLCLK = 0x0203;
    const uint WM_RBUTTONDOWN = 0x0204;
    const uint WM_RBUTTONUP = 0x0205;
    const uint WM_RBUTTONDBLCLK = 0x0206;
    const uint WM_MBUTTONDOWN = 0x0207;
    const uint WM_MBUTTONUP = 0x0208;
    const uint WM_MBUTTONDBLCLK = 0x0209;
    const uint WM_MOUSEWHEEL = 0x020A;
    const uint WM_MOUSEHWHEEL = 0x020E;

    const uint WM_KEYDOWN = 0x0100;
    const uint WM_KEYUP = 0x0101;
    const uint WM_CHAR = 0x0102;
    const uint WM_SYSKEYDOWN = 0x0104;
    const uint WM_SYSKEYUP = 0x0105;

    const int MK_LBUTTON = 0x0001;
    const int MK_RBUTTON = 0x0002;
    const int MK_MBUTTON = 0x0010;
    const int WHEEL_DELTA = 120;
    const int VK_MENU = 0x12;
    const int VK_RETURN = 0x0D;
    const int VK_TAB = 0x09;

    static IntPtr MakeLParam(int low, int high)
    {
        return new IntPtr(((high & 0xFFFF) << 16) | (low & 0xFFFF));
    }

    static IntPtr MakeWParam(int low, int high)
    {
        return new IntPtr(((high & 0xFFFF) << 16) | (low & 0xFFFF));
    }

    static IntPtr ResolveHandle(PcArgs args, out PcWindow window)
    {
        window = PcWindows.Find(args);
        IntPtr hWnd = new IntPtr(window.Handle);
        if (!IsWindow(hWnd)) throw new ArgumentException("Window " + window.Handle + " no longer exists. Call list_windows again.");
        return hWnd;
    }

    static IntPtr DeepestChildAtScreen(IntPtr root, int screenX, int screenY, out POINT clientPoint)
    {
        IntPtr current = root;
        for (int depth = 0; depth < 32; depth++)
        {
            POINT pt = new POINT { X = screenX, Y = screenY };
            ScreenToClient(current, ref pt);
            IntPtr child = ChildWindowFromPointEx(current, pt, CWP_SKIPINVISIBLE | CWP_SKIPDISABLED | CWP_SKIPTRANSPARENT);
            if (child == IntPtr.Zero || child == current)
            {
                clientPoint = pt;
                return current;
            }
            current = child;
        }
        clientPoint = new POINT { X = screenX, Y = screenY };
        ScreenToClient(current, ref clientPoint);
        return current;
    }

    static void ToScreen(long handle, int relX, int relY, out int screenX, out int screenY)
    {
        int left, top, width, height;
        if (!PcNative.WindowBounds(handle, out left, out top, out width, out height))
        {
            throw new InvalidOperationException("Could not read bounds for window " + handle + ".");
        }
        screenX = left + relX;
        screenY = top + relY;
    }

    static void ButtonMessages(string button, out uint down, out uint up, out uint dbl, out int mask)
    {
        down = WM_LBUTTONDOWN;
        up = WM_LBUTTONUP;
        dbl = WM_LBUTTONDBLCLK;
        mask = MK_LBUTTON;
        if (button == "right")
        {
            down = WM_RBUTTONDOWN;
            up = WM_RBUTTONUP;
            dbl = WM_RBUTTONDBLCLK;
            mask = MK_RBUTTON;
        }
        else if (button == "middle")
        {
            down = WM_MBUTTONDOWN;
            up = WM_MBUTTONUP;
            dbl = WM_MBUTTONDBLCLK;
            mask = MK_MBUTTON;
        }
    }

    public static void ClickAtScreen(long handle, int screenX, int screenY, string button, int count)
    {
        IntPtr root = new IntPtr(handle);
        if (!IsWindow(root)) throw new ArgumentException("Window " + handle + " no longer exists. Call list_windows again.");

        POINT pt;
        IntPtr target = DeepestChildAtScreen(root, screenX, screenY, out pt);
        IntPtr lParam = MakeLParam(pt.X, pt.Y);

        uint down, up, dbl;
        int mask;
        ButtonMessages(button, out down, out up, out dbl, out mask);

        PostMessage(target, WM_MOUSEMOVE, IntPtr.Zero, lParam);
        Thread.Sleep(15);
        for (int i = 0; i < count; i++)
        {
            uint downMsg = i > 0 ? dbl : down;
            PostMessage(target, downMsg, new IntPtr(mask), lParam);
            Thread.Sleep(25);
            PostMessage(target, up, IntPtr.Zero, lParam);
            if (i < count - 1) Thread.Sleep(40);
        }
    }

    public static object Click(PcArgs args)
    {
        PcWindow window;
        ResolveHandle(args, out window);
        int screenX, screenY;
        ToScreen(window.Handle, args.Int("x", 0), args.Int("y", 0), out screenX, out screenY);
        ClickAtScreen(window.Handle, screenX, screenY, args.Str("button"), args.Int("count", 1));
        return PcBridge.Result("window", PcWindows.Info(window));
    }

    public static object MoveMouse(PcArgs args)
    {
        PcWindow window;
        IntPtr root = ResolveHandle(args, out window);
        int screenX, screenY;
        ToScreen(window.Handle, args.Int("x", 0), args.Int("y", 0), out screenX, out screenY);

        POINT pt;
        IntPtr target = DeepestChildAtScreen(root, screenX, screenY, out pt);
        PostMessage(target, WM_MOUSEMOVE, IntPtr.Zero, MakeLParam(pt.X, pt.Y));
        return PcBridge.Result("window", PcWindows.Info(window));
    }

    public static object Drag(PcArgs args)
    {
        PcWindow window;
        IntPtr root = ResolveHandle(args, out window);
        int sx1, sy1, sx2, sy2;
        ToScreen(window.Handle, args.Int("x1", 0), args.Int("y1", 0), out sx1, out sy1);
        ToScreen(window.Handle, args.Int("x2", 0), args.Int("y2", 0), out sx2, out sy2);
        int durationMs = args.Int("durationMs", 400);

        POINT startPt;
        IntPtr target = DeepestChildAtScreen(root, sx1, sy1, out startPt);
        POINT endPt = new POINT { X = sx2, Y = sy2 };
        ScreenToClient(target, ref endPt);

        uint down, up, dbl;
        int mask;
        ButtonMessages(args.Str("button"), out down, out up, out dbl, out mask);

        PostMessage(target, WM_MOUSEMOVE, IntPtr.Zero, MakeLParam(startPt.X, startPt.Y));
        Thread.Sleep(15);
        PostMessage(target, down, new IntPtr(mask), MakeLParam(startPt.X, startPt.Y));

        int steps = Math.Max(5, durationMs / 15);
        for (int i = 1; i <= steps; i++)
        {
            double t = (double)i / steps;
            int curX = (int)Math.Round(startPt.X + (endPt.X - startPt.X) * t);
            int curY = (int)Math.Round(startPt.Y + (endPt.Y - startPt.Y) * t);
            PostMessage(target, WM_MOUSEMOVE, new IntPtr(mask), MakeLParam(curX, curY));
            Thread.Sleep(Math.Max(1, durationMs / steps));
        }

        PostMessage(target, up, IntPtr.Zero, MakeLParam(endPt.X, endPt.Y));
        return PcBridge.Result("window", PcWindows.Info(window));
    }

    public static object Scroll(PcArgs args)
    {
        PcWindow window;
        IntPtr root = ResolveHandle(args, out window);

        int left, top, width, height;
        if (!PcNative.WindowBounds(window.Handle, out left, out top, out width, out height))
        {
            throw new InvalidOperationException("Could not read bounds for window " + window.Handle + ".");
        }

        int relX = args.Has("x") ? args.Int("x", width / 2) : width / 2;
        int relY = args.Has("y") ? args.Int("y", height / 2) : height / 2;
        int screenX = left + relX;
        int screenY = top + relY;

        POINT pt;
        IntPtr target = DeepestChildAtScreen(root, screenX, screenY, out pt);

        int amount = args.Int("amount", 0);
        bool horizontal = args.Bool("horizontal", false);
        uint msg = horizontal ? WM_MOUSEHWHEEL : WM_MOUSEWHEEL;
        int direction = amount < 0 ? -1 : 1;
        int notches = Math.Abs(amount);
        IntPtr lParam = MakeLParam(screenX, screenY);

        for (int i = 0; i < notches; i++)
        {
            PostMessage(target, msg, MakeWParam(0, direction * WHEEL_DELTA), lParam);
            if (i < notches - 1) Thread.Sleep(15);
        }

        return PcBridge.Result("window", PcWindows.Info(window));
    }

    static IntPtr KeyboardTarget(IntPtr root, long handle, PcArgs args)
    {
        if (args.Has("x") && args.Has("y"))
        {
            int sx, sy;
            ToScreen(handle, args.Int("x", 0), args.Int("y", 0), out sx, out sy);
            POINT pt;
            return DeepestChildAtScreen(root, sx, sy, out pt);
        }

        uint pid;
        uint threadId = GetWindowThreadProcessId(root, out pid);
        if (threadId != 0)
        {
            GUITHREADINFO info = new GUITHREADINFO();
            info.cbSize = Marshal.SizeOf(typeof(GUITHREADINFO));
            if (GetGUIThreadInfo(threadId, ref info) && info.hwndFocus != IntPtr.Zero)
            {
                if (info.hwndFocus == root || IsChild(root, info.hwndFocus))
                {
                    return info.hwndFocus;
                }
            }
        }
        return root;
    }

    static IntPtr KeyLParam(int vk, bool up, bool alt)
    {
        uint scan = MapVirtualKey((uint)vk, 0);
        uint lParam = 1u | (scan << 16);
        if (PcNative.IsExtendedKey((ushort)vk)) lParam |= (1u << 24);
        if (alt) lParam |= (1u << 29);
        if (up) lParam |= (1u << 30) | (1u << 31);
        return new IntPtr(unchecked((int)lParam));
    }

    public static void SendTextToHandle(IntPtr target, string text)
    {
        string normalized = text.Replace("\r\n", "\n");
        foreach (char c in normalized)
        {
            if (c == '\n' || c == '\r')
            {
                PostMessage(target, WM_KEYDOWN, new IntPtr(VK_RETURN), KeyLParam(VK_RETURN, false, false));
                PostMessage(target, WM_KEYUP, new IntPtr(VK_RETURN), KeyLParam(VK_RETURN, true, false));
            }
            else if (c == '\t')
            {
                PostMessage(target, WM_KEYDOWN, new IntPtr(VK_TAB), KeyLParam(VK_TAB, false, false));
                PostMessage(target, WM_KEYUP, new IntPtr(VK_TAB), KeyLParam(VK_TAB, true, false));
            }
            else
            {
                PostMessage(target, WM_CHAR, new IntPtr(c), new IntPtr(1));
            }
            Thread.Sleep(5);
        }
    }

    public static void SendKeysToHandle(IntPtr target, int[] keys, int repeat)
    {
        bool hasAlt = false;
        foreach (int k in keys)
        {
            if (k == VK_MENU) hasAlt = true;
        }

        uint downMsg = hasAlt ? WM_SYSKEYDOWN : WM_KEYDOWN;
        uint upMsg = hasAlt ? WM_SYSKEYUP : WM_KEYUP;

        for (int r = 0; r < repeat; r++)
        {
            foreach (int key in keys)
            {
                PostMessage(target, downMsg, new IntPtr(key), KeyLParam(key, false, hasAlt));
                Thread.Sleep(10);
            }
            Thread.Sleep(20);
            for (int i = keys.Length - 1; i >= 0; i--)
            {
                PostMessage(target, upMsg, new IntPtr(keys[i]), KeyLParam(keys[i], true, hasAlt));
                Thread.Sleep(10);
            }
            if (r < repeat - 1) Thread.Sleep(40);
        }
    }

    public static object TypeText(PcArgs args)
    {
        PcWindow window;
        IntPtr root = ResolveHandle(args, out window);
        IntPtr target = KeyboardTarget(root, window.Handle, args);
        if (args.Bool("clear", false))
        {
            SendKeysToHandle(target, new int[] { 0x11, 0x41 }, 1);
            Thread.Sleep(20);
            SendKeysToHandle(target, new int[] { 0x2E }, 1);
            Thread.Sleep(20);
        }
        SendTextToHandle(target, args.Str("text"));
        return PcBridge.Result("window", PcWindows.Info(window));
    }

    public static object PressKeys(PcArgs args)
    {
        PcWindow window;
        IntPtr root = ResolveHandle(args, out window);
        IntPtr target = KeyboardTarget(root, window.Handle, args);
        SendKeysToHandle(target, args.Ints("keys"), args.Int("repeat", 1));
        return PcBridge.Result("window", PcWindows.Info(window));
    }

    public static object Screenshot(PcArgs args)
    {
        PcWindow window;
        IntPtr hWnd = ResolveHandle(args, out window);
        if (PcNative.IsWindowMinimized(window.Handle))
        {
            throw new InvalidOperationException("Cannot capture minimized window '" + window.Title + "'. Restore it first with window_action.");
        }

        int left, top, width, height;
        if (!PcNative.WindowBounds(window.Handle, out left, out top, out width, out height) || width < 1 || height < 1)
        {
            throw new InvalidOperationException("Window '" + window.Title + "' has no visible size to capture.");
        }

        int maxSide = args.Int("maxSide", 1280);
        int maxBase64 = args.Int("maxBase64", 700 * 1024);

        using (Bitmap capture = new Bitmap(width, height, PixelFormat.Format24bppRgb))
        {
            using (Graphics graphics = Graphics.FromImage(capture))
            {
                IntPtr hdc = graphics.GetHdc();
                try
                {
                    if (!PrintWindow(hWnd, hdc, PW_RENDERFULLCONTENT))
                    {
                        if (!PrintWindow(hWnd, hdc, 0))
                        {
                            throw new InvalidOperationException("Windows could not capture window '" + window.Title + "' in the background.");
                        }
                    }
                }
                finally
                {
                    graphics.ReleaseHdc(hdc);
                }
            }

            Dictionary<string, object> result = PcScreen.EncodeCapture(capture, 0, 0, maxSide, maxBase64);
            result["window"] = PcWindows.Info(window);
            return result;
        }
    }
}
