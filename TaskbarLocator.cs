using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace TaskbarQuotaBar;

internal enum TaskbarEdge { Bottom, Top, Left, Right }

// A monitor, as plain data so tests can describe monitors that are not plugged in
internal sealed class ScreenSlot
{
    public string DeviceName { get; set; } = "";
    public Rectangle Bounds { get; set; }
    public Rectangle WorkingArea { get; set; }
    public bool Primary { get; set; }

    public static ScreenSlot From(Screen s) => new() { DeviceName = s.DeviceName, Bounds = s.Bounds, WorkingArea = s.WorkingArea, Primary = s.Primary };
}

internal sealed class TaskbarInfo
{
    public IntPtr Hwnd { get; set; }
    public ScreenSlot Screen { get; set; } = new();
    public Rectangle Rect { get; set; }
    public TaskbarEdge Edge { get; set; }
    public bool AutoHide { get; set; }
    public bool HiddenNow { get; set; }
    public float Scale { get; set; } = 1f;
    public Rectangle? NotifyArea { get; set; }
    public bool Horizontal => Edge is TaskbarEdge.Bottom or TaskbarEdge.Top;

    public bool SameLayout(TaskbarInfo? o) =>
        o is not null && o.Hwnd == Hwnd && o.Rect == Rect && o.Edge == Edge && Math.Abs(o.Scale - Scale) < 0.001f && o.Screen.DeviceName == Screen.DeviceName;
}

// One place that answers "where is the taskbar on this screen, and how does it look right now"
internal static class TaskbarLocator
{
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string? className, string? windowName);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    private const uint ABM_GETSTATE = 0x4;
    private const int ABS_AUTOHIDE = 0x1;

    private sealed class RawTaskbar
    {
        public IntPtr Hwnd;
        public bool Primary;
        public Rectangle Rect;
    }

    // Test mode only: replace the real taskbars and screens
    public static Func<(ScreenSlot[] Screens, List<(Rectangle Rect, bool Primary)> Bars, bool AutoHide, float Scale)>? TestOverride { get; set; }

    public static ScreenSlot[] AllScreens() => TestOverride?.Invoke().Screens ?? Screen.AllScreens.Select(ScreenSlot.From).ToArray();

    private static List<RawTaskbar> EnumerateTaskbars()
    {
        if (TestOverride is not null)
            return TestOverride().Bars.Select(b => new RawTaskbar { Rect = b.Rect, Primary = b.Primary }).ToList();

        var list = new List<RawTaskbar>();
        var sb = new StringBuilder(64);
        EnumWindows((h, _) =>
        {
            sb.Clear();
            GetClassName(h, sb, sb.Capacity);
            var cls = sb.ToString();
            bool primary = cls == "Shell_TrayWnd";
            if ((primary || cls == "Shell_SecondaryTrayWnd") && GetWindowRect(h, out var r))
                list.Add(new RawTaskbar { Hwnd = h, Primary = primary, Rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) });
            return true;
        }, IntPtr.Zero);
        return list;
    }

    private static bool IsAutoHide()
    {
        if (TestOverride is not null) return TestOverride().AutoHide;
        try
        {
            var abd = new APPBARDATA { cbSize = Marshal.SizeOf(typeof(APPBARDATA)) };
            return ((long)SHAppBarMessage(ABM_GETSTATE, ref abd) & ABS_AUTOHIDE) != 0;
        }
        catch { return false; }
    }

    private static ScreenSlot ScreenOf(Rectangle rect, ScreenSlot[] screens)
    {
        // The screen this taskbar belongs to: the one it overlaps most, or the nearest one when it is slid out of view
        ScreenSlot best = screens[0];
        long bestArea = -1;
        foreach (var s in screens)
        {
            var i = Rectangle.Intersect(s.Bounds, rect);
            long area = i.IsEmpty ? 0 : (long)i.Width * i.Height;
            if (area > bestArea) { bestArea = area; best = s; }
        }
        if (bestArea > 0) return best;
        var c = new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
        return screens.OrderBy(s => Distance(s.Bounds, c)).First();
    }

    private static double Distance(Rectangle r, Point p)
    {
        int dx = Math.Max(Math.Max(r.Left - p.X, 0), p.X - r.Right);
        int dy = Math.Max(Math.Max(r.Top - p.Y, 0), p.Y - r.Bottom);
        return Math.Sqrt((double)dx * dx + (double)dy * dy);
    }

    // The taskbar on the chosen screen; falls back to the main taskbar when that screen has none
    public static TaskbarInfo Find(int screenIndex)
    {
        var screens = AllScreens();
        var wanted = screenIndex >= 0 && screenIndex < screens.Length
            ? screens[screenIndex]
            : screens.FirstOrDefault(s => s.Primary) ?? screens[0];

        var bars = EnumerateTaskbars();
        var match = bars.FirstOrDefault(b => ScreenOf(b.Rect, screens).DeviceName == wanted.DeviceName)
                    ?? bars.FirstOrDefault(b => b.Primary)
                    ?? bars.FirstOrDefault();

        bool autoHide = IsAutoHide();
        if (match is null)
        {
            // No taskbar window at all: assume a bottom bar in the space Windows reserves
            var b = wanted.Bounds;
            int h = Math.Max(30, b.Height - wanted.WorkingArea.Height);
            if (h > b.Height / 4) h = 48;
            return new TaskbarInfo { Screen = wanted, Rect = new Rectangle(b.Left, b.Bottom - h, b.Width, h), Edge = TaskbarEdge.Bottom, Scale = ScaleFor(IntPtr.Zero) };
        }

        var screen = ScreenOf(match.Rect, screens);
        var info = new TaskbarInfo
        {
            Hwnd = match.Hwnd,
            Screen = screen,
            Rect = match.Rect,
            AutoHide = autoHide,
            Scale = ScaleFor(match.Hwnd)
        };

        var sb2 = screen.Bounds;
        var rect = match.Rect;
        if (rect.Width >= rect.Height)
            info.Edge = rect.Top + rect.Height / 2 < sb2.Top + sb2.Height / 2 ? TaskbarEdge.Top : TaskbarEdge.Bottom;
        else
            info.Edge = rect.Left + rect.Width / 2 < sb2.Left + sb2.Width / 2 ? TaskbarEdge.Left : TaskbarEdge.Right;

        if (autoHide)
        {
            var vis = Rectangle.Intersect(rect, sb2);
            int thickness = info.Horizontal ? rect.Height : rect.Width;
            int shown = vis.IsEmpty ? 0 : (info.Horizontal ? vis.Height : vis.Width);
            info.HiddenNow = shown < thickness / 2;
        }

        if (match.Primary && match.Hwnd != IntPtr.Zero)
        {
            var notify = FindWindowEx(match.Hwnd, IntPtr.Zero, "TrayNotifyWnd", null);
            if (notify != IntPtr.Zero && GetWindowRect(notify, out var nr) && nr.Right > nr.Left)
                info.NotifyArea = Rectangle.FromLTRB(nr.Left, nr.Top, nr.Right, nr.Bottom);
        }
        return info;
    }

    private static float ScaleFor(IntPtr hwnd)
    {
        if (TestOverride is not null) return TestOverride().Scale;
        try
        {
            if (hwnd != IntPtr.Zero)
            {
                uint dpi = GetDpiForWindow(hwnd);
                if (dpi >= 72) return dpi / 96f;
            }
        }
        catch { }
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        return g.DpiX / 96f;
    }

    // Windows 11 with icons in the middle; Windows 10 and "left" alignment keep icons on the left
    public static bool? TestIconsCentered { get; set; }
    public static bool? TestWidgetsShown { get; set; }

    public static bool IconsCentered()
    {
        if (TestIconsCentered is bool tc) return tc;
        if (Environment.OSVersion.Version.Build < 22000) return false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
            return key?.GetValue("TaskbarAl") is not int al || al != 0;
        }
        catch { return true; }
    }

    public static bool WidgetsShown()
    {
        if (TestWidgetsShown is bool tw) return tw;
        if (Environment.OSVersion.Version.Build < 22000) return false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
            return key?.GetValue("TaskbarDa") is not int da || da != 0;
        }
        catch { return true; }
    }

    // Where a strip of the given size goes on this taskbar.
    // offset is in 100%-scale pixels along the taskbar; -1 = pick a free spot automatically.
    public static Point Place(TaskbarInfo tb, Size size, int offset, int autoOffset)
    {
        var r = tb.Rect;
        int along = offset >= 0 ? offset : autoOffset;
        int px = (int)Math.Round(along * tb.Scale);
        if (tb.Horizontal)
        {
            // Never run into the clock / notification area, even when the strip grows wider
            int x = r.Left + MathEx.Clamp(px, 0, Math.Max(0, UsableRight(tb) - size.Width));
            int y = r.Top + Math.Max(0, (r.Height - size.Height) / 2);
            return new Point(x, y);
        }
        else
        {
            int x = r.Left + Math.Max(0, (r.Width - size.Width) / 2);
            int y = r.Top + MathEx.Clamp(px, 0, Math.Max(0, r.Height - size.Height));
            return new Point(x, y);
        }
    }

    // Distance from the taskbar's left edge to where the clock / notification area starts
    public static int UsableRight(TaskbarInfo tb)
    {
        var r = tb.Rect;
        var gaps = FreeGaps(tb);
        if (gaps is { Count: > 0 } && gaps[gaps.Count - 1].End < r.Width) return gaps[gaps.Count - 1].End;
        if (tb.NotifyArea is Rectangle n && n.Left > r.Left) return n.Left - r.Left - (int)(4 * tb.Scale);
        return r.Width - (int)(120 * tb.Scale);
    }

    // Test mode only: free stretches of the taskbar, in screen pixels from its left edge
    public static List<(int Start, int End)>? TestGaps { get; set; }
    // Test mode only: where the widgets (weather) button is, in pixels from the taskbar's left edge
    public static (int Start, int End)? TestWidgets { get; set; }

    // Raised (on a background thread) when a fresh look at a taskbar found the free space changed
    public static event Action? GapsChanged;

    private sealed class GapEntry
    {
        public Rectangle Rect;
        public DateTime At;
        public List<(int Start, int End)>? Gaps;
        public (int Start, int End)? Widgets;
        public bool Reading;
    }

    // The widgets (weather) button as Windows last reported it; null when there is none
    private static (int Start, int End)? WidgetsSpan(TaskbarInfo tb)
    {
        if (TestOverride is not null) return TestWidgets;
        lock (s_gaps)
            return s_gaps.TryGetValue(tb.Hwnd, out var e) && e.Rect == tb.Rect ? e.Widgets : null;
    }

    private static readonly Dictionary<IntPtr, GapEntry> s_gaps = new();

    // Stretches of the taskbar not covered by Start, search, app icons, widgets or the clock area, as Windows
    // itself reports them, sorted left to right. Never waits: answers from the last look and refreshes it in
    // the background. null when Windows has not told us yet or cannot tell (then simple rules are used).
    public static List<(int Start, int End)>? FreeGaps(TaskbarInfo tb)
    {
        if (TestOverride is not null) return TestGaps;
        if (!tb.Horizontal || tb.Hwnd == IntPtr.Zero) return null;

        GapEntry entry;
        lock (s_gaps)
        {
            if (!s_gaps.TryGetValue(tb.Hwnd, out entry!)) s_gaps[tb.Hwnd] = entry = new GapEntry();
            bool fresh = entry.Rect == tb.Rect && (DateTime.Now - entry.At).TotalSeconds < 5;
            if (fresh || entry.Reading) return entry.Rect == tb.Rect ? entry.Gaps : null;
            entry.Reading = true;
        }

        var hwnd = tb.Hwnd;
        var rect = tb.Rect;
        var started = DateTime.Now;
        Task.Run(() =>
        {
            var read = ReadGaps(hwnd, rect);
            bool changed;
            lock (s_gaps)
            {
                entry.Reading = false;
                // A newer look for another taskbar size already landed while this one ran: keep that
                if (entry.Rect != rect && entry.At > started) return;
                changed = Store(entry, rect, read);
            }
            if (changed) GapsChanged?.Invoke();
        });
        return entry.Rect == tb.Rect ? entry.Gaps : null;
    }

    // Saves a look at the taskbar. A look that failed (an app was opening or closing just then) does not wipe out
    // the last good one; it is simply tried again a moment later. Returns whether what we know changed.
    private static bool Store(GapEntry entry, Rectangle rect, (List<(int Start, int End)>? Gaps, (int Start, int End)? Widgets) read)
    {
        if (read.Gaps is null && entry.Gaps is not null && entry.Rect == rect)
        {
            entry.At = DateTime.Now.AddSeconds(-3);
            return false;
        }
        bool changed = entry.Rect != rect || !SameGaps(entry.Gaps, read.Gaps) || entry.Widgets != read.Widgets;
        entry.Rect = rect;
        entry.Gaps = read.Gaps;
        entry.Widgets = read.Widgets;
        entry.At = DateTime.Now;
        return changed;
    }

    private static bool SameGaps(List<(int, int)>? a, List<(int, int)>? b) =>
        a is null ? b is null : b is not null && a.SequenceEqual(b);

    private static (List<(int Start, int End)>? Gaps, (int Start, int End)? Widgets) ReadGaps(IntPtr hwnd, Rectangle r)
    {
        try
        {
            var root = System.Windows.Automation.AutomationElement.FromHandle(hwnd);
            var items = root.FindAll(System.Windows.Automation.TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
            var taken = new List<(int S, int E)>();
            (int, int)? widgets = null;
            foreach (System.Windows.Automation.AutomationElement el in items)
            {
                var c = el.Current;
                bool button = c.ControlType == System.Windows.Automation.ControlType.Button;
                bool tray = c.ClassName == "TrayNotifyWnd";
                if (!button && !tray) continue;
                var b = c.BoundingRectangle;
                if (b.IsEmpty || b.Width <= 0 || b.Width > r.Width / 2.0) continue;
                int s = (int)b.Left - r.Left, e = (int)b.Right - r.Left;
                if (e <= 0 || s >= r.Width) continue;
                taken.Add((Math.Max(0, s), Math.Min(r.Width, e)));
                if (c.AutomationId == "WidgetsButton") widgets = (Math.Max(0, s), Math.Min(r.Width, e));
            }
            if (taken.Count == 0) return (null, null);

            taken.Sort((a, b2) => a.S.CompareTo(b2.S));
            var gaps = new List<(int, int)>();
            int cursor = 0;
            foreach (var (s, e) in taken)
            {
                if (s > cursor) gaps.Add((cursor, s));
                cursor = Math.Max(cursor, e);
            }
            if (cursor < r.Width) gaps.Add((cursor, r.Width));
            return (gaps, widgets);
        }
        catch
        {
            return (null, null);
        }
    }

    private static int Len((int Start, int End) g) => g.End - g.Start;

    // Free stretches with the space another strip already uses (avoid, in screen pixels) taken out
    private static List<(int Start, int End)>? FreeFor(TaskbarInfo tb, Rectangle? avoid)
    {
        var gaps = FreeGaps(tb);
        if (gaps is null || avoid is not Rectangle a || a.Width <= 0) return gaps;
        int pad = (int)(6 * tb.Scale);
        int s = a.Left - tb.Rect.Left - pad, e = a.Right - tb.Rect.Left + pad;
        var left = new List<(int Start, int End)>();
        foreach (var g in gaps)
        {
            if (g.End <= s || g.Start >= e) { left.Add(g); continue; }
            if (g.Start < s) left.Add((g.Start, s));
            if (g.End > e) left.Add((e, g.End));
        }
        return left;
    }

    // Whether a strip at this spot stays clear of icons, Start, the clock and avoid (always true when Windows did not say)
    public static bool Fits(TaskbarInfo tb, Point pos, Size size, Rectangle? avoid = null)
    {
        if (!tb.Horizontal) return true;
        var gaps = FreeFor(tb, avoid);
        if (gaps is null) return true;
        int s = pos.X - tb.Rect.Left, e = s + size.Width;
        return gaps.Any(g => s >= g.Start && e <= g.End);
    }

    // Moves a strip that would cover icons into the nearest free stretch that holds it, if one is close by
    // (within maxShift 100%-scale pixels). null when there is none: the caller then tries a smaller form.
    public static Point? NudgeIntoFree(TaskbarInfo tb, Point pos, Size size, int maxShift = 150, Rectangle? avoid = null)
    {
        if (Fits(tb, pos, size, avoid)) return pos;
        var gaps = FreeFor(tb, avoid);
        if (!tb.Horizontal || gaps is null) return null;
        int at = pos.X - tb.Rect.Left;
        int best = int.MaxValue, bestAt = 0;
        foreach (var g in gaps)
        {
            if (Len(g) < size.Width) continue;
            int target = MathEx.Clamp(at, g.Start, g.End - size.Width);
            int shift = Math.Abs(target - at);
            if (shift < best) { best = shift; bestAt = target; }
        }
        if (best > maxShift * tb.Scale) return null;
        return new Point(tb.Rect.Left + bestAt, pos.Y);
    }

    // When even the narrow strip fits no free stretch: the spot that covers the least of Start, the app icons
    // and the clock. The widgets (weather) button counts as free here, since covering it hides nothing essential.
    // null when Windows did not say where things are.
    public static Point? LeastCovering(TaskbarInfo tb, Point pos, Size size)
    {
        var gaps = FreeGaps(tb);
        if (!tb.Horizontal || gaps is not { Count: > 0 }) return null;
        int width = tb.Rect.Width;
        int margin = (int)(8 * tb.Scale);

        var free = new List<(int Start, int End)>(gaps);
        if (WidgetsSpan(tb) is (int, int) w) free.Add(w);
        free.Sort((a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<(int Start, int End)>();
        foreach (var f in free)
        {
            if (merged.Count > 0 && f.Start <= merged[merged.Count - 1].End)
                merged[merged.Count - 1] = (merged[merged.Count - 1].Start, Math.Max(merged[merged.Count - 1].End, f.End));
            else merged.Add(f);
        }

        int Covered(int x) => size.Width - merged.Sum(m => Math.Max(0, Math.Min(m.End, x + size.Width) - Math.Max(m.Start, x)));

        int bestX = 0, best = int.MaxValue;
        foreach (var m in merged)
        {
            if (Len(m) >= size.Width + 2 * margin) return new Point(tb.Rect.Left + m.Start + margin, pos.Y);
            foreach (int x in new[] { m.Start, m.End - size.Width })
            {
                int at = MathEx.Clamp(x, 0, Math.Max(0, width - size.Width));
                int c = Covered(at);
                if (c < best) { best = c; bestX = at; }
            }
        }
        return new Point(tb.Rect.Left + bestX, pos.Y);
    }
    // Default spot for the quota strip, in 100%-scale pixels along the taskbar.
    // keep: where it is now (-1 = nowhere yet); it stays there while it still fits, so it does not jump around.
    // roomFor: extra width to keep free right after it for the pets (0 = none).
    public static int AutoQuotaOffset(TaskbarInfo tb, Size quotaPx, int roomFor = 0, int keep = -1)
    {
        var r = tb.Rect;
        float s = tb.Scale;
        if (!tb.Horizontal)
        {
            // Above the clock / notification area at the bottom of a side taskbar
            int bottom = tb.NotifyArea is Rectangle n ? n.Top - r.Top : r.Height - (int)(140 * s);
            return (int)((bottom - quotaPx.Height - 8 * s) / s);
        }

        int margin = (int)(8 * s);
        var gaps = FreeGaps(tb);
        if (gaps is { Count: > 0 })
        {
            int both = quotaPx.Width + roomFor + 2 * margin;
            int one = quotaPx.Width + 2 * margin;

            if (keep >= 0)
            {
                int at = (int)Math.Round(keep * s);
                if (gaps.Any(g => at >= g.Start && at + quotaPx.Width <= g.End)) return keep;
            }

            // First free stretch (left to right) that holds everything; else one that holds the numbers; else the widest
            var spot = gaps.FirstOrDefault(g => Len(g) >= both);
            if (Len(spot) == 0) spot = gaps.FirstOrDefault(g => Len(g) >= one);
            if (Len(spot) == 0) spot = gaps.OrderByDescending(Len).First();

            // The app icons are the widest taken block; new icons grow out of it, so hug the far end of the stretch
            var blocks = new List<(int Start, int End)>();
            int edge = 0;
            foreach (var g in gaps) { if (g.Start > edge) blocks.Add((edge, g.Start)); edge = g.End; }
            if (edge < r.Width) blocks.Add((edge, r.Width));
            bool rightOfIcons = blocks.Count > 0 && spot.Start >= blocks.OrderByDescending(Len).First().End;

            int used = Len(spot) >= both ? both - 2 * margin : quotaPx.Width;
            int quota = rightOfIcons ? Math.Max(spot.Start + margin, spot.End - margin - used) : spot.Start + margin;
            return (int)(quota / s);
        }

        // Windows did not say where the icons are: Windows 11 centered icons leave the left side free,
        // otherwise sit just left of the clock / notification area
        if (IconsCentered()) return WidgetsShown() ? 122 : 12;
        return Math.Max(0, (int)((UsableRight(tb) - quotaPx.Width - roomFor - margin) / s));
    }

    // Default spot for the pets: right after the numbers when that is free, else any free stretch that holds them.
    // besideAfter: where the pets would start right after the numbers, in 100%-scale pixels (-1 = numbers on another taskbar).
    // avoid: where the numbers are (screen pixels), so the pets never land on top of them.
    // Fits = false when no free place holds them (they are then not shown).
    public static (int Offset, bool Fits) AutoPetOffset(TaskbarInfo tb, Size petPx, int besideAfter, int keep = -1, Rectangle? avoid = null)
    {
        float s = tb.Scale;
        int margin = (int)(8 * s);
        var gaps = FreeFor(tb, avoid);
        if (gaps is null)
        {
            if (besideAfter >= 0) return (besideAfter, true);
            return (AutoQuotaOffset(tb, petPx), true);
        }

        bool FitsAt(int along)
        {
            int at = (int)Math.Round(along * s);
            return gaps.Any(g => at >= g.Start && at + petPx.Width <= g.End);
        }

        if (keep >= 0 && FitsAt(keep)) return (keep, true);
        if (besideAfter >= 0 && FitsAt(besideAfter)) return (besideAfter, true);
        var spot = gaps.FirstOrDefault(g => Len(g) >= petPx.Width + 2 * margin);
        if (Len(spot) == 0) return (0, false);
        return ((int)((spot.Start + margin) / s), true);
    }

    // Converts a dropped window position back into an offset along the taskbar (100%-scale pixels)
    public static int OffsetFrom(TaskbarInfo tb, Point windowPos, Size size)
    {
        var r = tb.Rect;
        int px = tb.Horizontal
            ? MathEx.Clamp(windowPos.X - r.Left, 0, Math.Max(0, r.Width - size.Width))
            : MathEx.Clamp(windowPos.Y - r.Top, 0, Math.Max(0, r.Height - size.Height));
        return (int)Math.Round(px / tb.Scale);
    }
}
