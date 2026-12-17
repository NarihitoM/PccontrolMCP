using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

public static class PcUi
{
    static readonly HashSet<string> Interactive = new HashSet<string>
    {
        "Button", "Edit", "CheckBox", "ComboBox", "ListItem", "MenuItem", "Hyperlink", "TabItem", "RadioButton",
        "TreeItem", "Slider", "SplitButton", "Document", "DataItem", "Spinner",
    };

    static readonly AutomationProperty[] CachedProperties =
    {
        AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.AutomationIdProperty,
        AutomationElement.BoundingRectangleProperty, AutomationElement.IsEnabledProperty,
        AutomationElement.HasKeyboardFocusProperty, AutomationElement.IsOffscreenProperty, ValuePattern.ValueProperty,
    };

    const int SPARSE_TREE = 15;
    const int RETRY_DELAY_MS = 500;
    const string ADMIN_WINDOW =
        "Windows does not allow reading this window. It is probably running as administrator (like Task Manager). Use screenshot instead.";

    static List<AutomationElement> lastRead = new List<AutomationElement>();
    static List<AutomationElement> bgLastRead = new List<AutomationElement>();
    static long bgWindowHandle = 0;

    static AutomationElementCollection Collect(long handle)
    {
        CacheRequest request = new CacheRequest();
        foreach (AutomationProperty property in CachedProperties) request.Add(property);
        request.TreeScope = TreeScope.Element;

        try
        {
            AutomationElement root = AutomationElement.FromHandle(new IntPtr(handle));
            using (request.Activate())
            {
                return root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsControlElementProperty, true));
            }
        }
        catch (ElementNotAvailableException)
        {
            throw new InvalidOperationException("The window closed while reading it. Call list_windows again.");
        }
        catch (InvalidOperationException)
        {
            throw new InvalidOperationException(ADMIN_WINDOW);
        }
        catch (UnauthorizedAccessException)
        {
            throw new InvalidOperationException(ADMIN_WINDOW);
        }
    }

    static object Cached(AutomationElement element, AutomationProperty property)
    {
        try
        {
            object value = element.GetCachedPropertyValue(property, true);
            return value == AutomationElement.NotSupported ? null : value;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    static string Text(object value)
    {
        return value == null ? "" : Convert.ToString(value);
    }

    public static object Read(PcArgs args)
    {
        long handle = args.Has("handle") ? args.Long("handle") : PcNative.ForegroundHandle();
        if (handle == 0) throw new InvalidOperationException("No window is in the foreground. Use focus_window first.");
        int maxElements = args.Int("maxElements", 150);

        AutomationElementCollection found = Collect(handle);
        if (found.Count < SPARSE_TREE)
        {
            Thread.Sleep(RETRY_DELAY_MS);
            found = Collect(handle);
        }

        List<AutomationElement> kept = new List<AutomationElement>();
        List<Dictionary<string, object>> elements = new List<Dictionary<string, object>>();
        bool truncated = false;

        foreach (AutomationElement element in found)
        {
            if (elements.Count >= maxElements)
            {
                truncated = true;
                break;
            }
            if (true.Equals(Cached(element, AutomationElement.IsOffscreenProperty))) continue;
            object bounds = Cached(element, AutomationElement.BoundingRectangleProperty);
            if (!(bounds is Rect)) continue;
            Rect rect = (Rect)bounds;
            if (rect.IsEmpty || rect.Width < 1 || rect.Height < 1) continue;

            ControlType controlType = Cached(element, AutomationElement.ControlTypeProperty) as ControlType;
            string type = controlType == null ? "" : controlType.ProgrammaticName.Replace("ControlType.", "");
            string name = Text(Cached(element, AutomationElement.NameProperty));
            string value = Text(Cached(element, ValuePattern.ValueProperty));
            if (name.Length == 0 && value.Length == 0 && !Interactive.Contains(type)) continue;

            kept.Add(element);
            elements.Add(new Dictionary<string, object>
            {
                { "index", elements.Count }, { "type", type }, { "name", name }, { "value", value },
                { "automationId", Text(Cached(element, AutomationElement.AutomationIdProperty)) },
                { "x", (int)rect.X }, { "y", (int)rect.Y }, { "width", (int)rect.Width }, { "height", (int)rect.Height },
                { "enabled", true.Equals(Cached(element, AutomationElement.IsEnabledProperty)) },
                { "focused", true.Equals(Cached(element, AutomationElement.HasKeyboardFocusProperty)) },
            });
        }

        lastRead = kept;
        return new Dictionary<string, object>
        {
            { "window", PcWindows.Info(PcNative.Describe(new IntPtr(handle))) },
            { "elements", elements },
            { "truncated", truncated },
        };
    }

    static AutomationElement Find(int index)
    {
        if (lastRead.Count == 0) throw new InvalidOperationException("No screen read yet. Call get_ui first.");
        if (index < 0 || index >= lastRead.Count)
        {
            throw new ArgumentException("Element " + index + " not found. Call get_ui again to refresh.");
        }
        return lastRead[index];
    }

    public static bool Invoke(int index)
    {
        object pattern;
        if (!Find(index).TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) return false;
        ((InvokePattern)pattern).Invoke();
        return true;
    }

    public static void Focus(int index)
    {
        Find(index).SetFocus();
    }

    public static bool SetValue(int index, string text)
    {
        object pattern;
        if (!Find(index).TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) return false;
        ((ValuePattern)pattern).SetValue(text);
        return true;
    }

    public static object ReadBackground(PcArgs args)
    {
        PcWindow window = PcWindows.Find(args);
        long handle = window.Handle;
        int maxElements = args.Int("maxElements", 150);

        int winLeft, winTop, winWidth, winHeight;
        PcNative.WindowBounds(handle, out winLeft, out winTop, out winWidth, out winHeight);

        AutomationElementCollection found = Collect(handle);
        if (found.Count < SPARSE_TREE)
        {
            Thread.Sleep(RETRY_DELAY_MS);
            found = Collect(handle);
        }

        List<AutomationElement> kept = new List<AutomationElement>();
        List<Dictionary<string, object>> elements = new List<Dictionary<string, object>>();
        bool truncated = false;

        foreach (AutomationElement element in found)
        {
            if (elements.Count >= maxElements)
            {
                truncated = true;
                break;
            }
            if (true.Equals(Cached(element, AutomationElement.IsOffscreenProperty))) continue;
            object bounds = Cached(element, AutomationElement.BoundingRectangleProperty);
            if (!(bounds is Rect)) continue;
            Rect rect = (Rect)bounds;
            if (rect.IsEmpty || rect.Width < 1 || rect.Height < 1) continue;

            ControlType controlType = Cached(element, AutomationElement.ControlTypeProperty) as ControlType;
            string type = controlType == null ? "" : controlType.ProgrammaticName.Replace("ControlType.", "");
            string name = Text(Cached(element, AutomationElement.NameProperty));
            string value = Text(Cached(element, ValuePattern.ValueProperty));
            if (name.Length == 0 && value.Length == 0 && !Interactive.Contains(type)) continue;

            kept.Add(element);
            elements.Add(new Dictionary<string, object>
            {
                { "index", elements.Count }, { "type", type }, { "name", name }, { "value", value },
                { "automationId", Text(Cached(element, AutomationElement.AutomationIdProperty)) },
                { "x", (int)rect.X - winLeft }, { "y", (int)rect.Y - winTop },
                { "width", (int)rect.Width }, { "height", (int)rect.Height },
                { "enabled", true.Equals(Cached(element, AutomationElement.IsEnabledProperty)) },
                { "focused", true.Equals(Cached(element, AutomationElement.HasKeyboardFocusProperty)) },
            });
        }

        bgLastRead = kept;
        bgWindowHandle = handle;
        return new Dictionary<string, object>
        {
            { "window", PcWindows.Info(window) },
            { "elements", elements },
            { "truncated", truncated },
        };
    }

    static AutomationElement FindBg(int index)
    {
        if (bgLastRead.Count == 0 || bgWindowHandle == 0)
        {
            throw new InvalidOperationException("No background window read yet. Call bg_get_ui first.");
        }
        if (index < 0 || index >= bgLastRead.Count)
        {
            throw new ArgumentException("Background element " + index + " not found. Call bg_get_ui again to refresh.");
        }
        return bgLastRead[index];
    }

    public static object BgTap(PcArgs args)
    {
        int index = args.Int("index", 0);
        string button = args.Str("button");
        int count = args.Int("count", 1);
        AutomationElement element = FindBg(index);

        if (button == "left" && count == 1)
        {
            object pattern;
            if (element.TryGetCurrentPattern(InvokePattern.Pattern, out pattern))
            {
                ((InvokePattern)pattern).Invoke();
                return new Dictionary<string, object> { { "method", "invoke" } };
            }
            if (element.TryGetCurrentPattern(TogglePattern.Pattern, out pattern))
            {
                ((TogglePattern)pattern).Toggle();
                return new Dictionary<string, object> { { "method", "toggle" } };
            }
            if (element.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern))
            {
                ((SelectionItemPattern)pattern).Select();
                return new Dictionary<string, object> { { "method", "select" } };
            }
            if (element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pattern))
            {
                ExpandCollapsePattern ec = (ExpandCollapsePattern)pattern;
                if (ec.Current.ExpandCollapseState == ExpandCollapseState.Collapsed) ec.Expand();
                else ec.Collapse();
                return new Dictionary<string, object> { { "method", "expand_collapse" } };
            }
        }

        Rect rect = element.Current.BoundingRectangle;
        if (rect.IsEmpty || rect.Width < 1 || rect.Height < 1)
        {
            throw new InvalidOperationException("Element " + index + " has no screen bounds. Call bg_get_ui again.");
        }
        int cx = (int)Math.Round(rect.X + rect.Width / 2.0);
        int cy = (int)Math.Round(rect.Y + rect.Height / 2.0);
        PcBackground.ClickAtScreen(bgWindowHandle, cx, cy, button, count);
        return new Dictionary<string, object> { { "method", "message" } };
    }

    public static object BgTypeElement(PcArgs args)
    {
        int index = args.Int("index", 0);
        string text = args.Str("text");
        bool clear = args.Bool("clear", false);
        AutomationElement element = FindBg(index);

        object pattern;
        if (element.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
        {
            ValuePattern vp = (ValuePattern)pattern;
            if (!vp.Current.IsReadOnly)
            {
                string next = clear ? text : (vp.Current.Value ?? "") + text;
                vp.SetValue(next);
                return new Dictionary<string, object> { { "method", "value_pattern" } };
            }
        }

        int nativeHandle = element.Current.NativeWindowHandle;
        IntPtr target = nativeHandle != 0 ? new IntPtr(nativeHandle) : new IntPtr(bgWindowHandle);
        if (clear)
        {
            PcBackground.SendKeysToHandle(target, new int[] { 0x11, 0x41 }, 1);
            Thread.Sleep(20);
            PcBackground.SendKeysToHandle(target, new int[] { 0x2E }, 1);
            Thread.Sleep(20);
        }
        PcBackground.SendTextToHandle(target, text);
        return new Dictionary<string, object> { { "method", "message" } };
    }
}
