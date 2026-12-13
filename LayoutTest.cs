namespace TaskbarQuotaBar;

// --test-layout: describes monitors and taskbars this computer may not have, and checks where the strips land
internal static class LayoutTest
{
    private static ScreenSlot S(string name, int x, int y, int w, int h, bool primary) =>
        new() { DeviceName = name, Bounds = new Rectangle(x, y, w, h), WorkingArea = new Rectangle(x, y, w, h - 48), Primary = primary };

    private static int _fails;

    private static void Check(string name, bool ok, string detail)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")}  {name}  {detail}");
        if (!ok) _fails++;
    }

    private static TaskbarInfo Use(ScreenSlot[] screens, List<(Rectangle, bool)> bars, int index, bool autoHide = false, float scale = 1f,
        bool centered = true, bool widgets = true, List<(int, int)>? gaps = null, (int, int)? widgetsAt = null)
    {
        TaskbarLocator.TestOverride = () => (screens, bars, autoHide, scale);
        TaskbarLocator.TestIconsCentered = centered;
        TaskbarLocator.TestWidgetsShown = widgets;
        TaskbarLocator.TestGaps = gaps;
        TaskbarLocator.TestWidgets = widgetsAt;
        return TaskbarLocator.Find(index);
    }

    private static Size Quota(TaskbarInfo tb) => tb.Horizontal
        ? new Size((int)Math.Ceiling(242 * tb.Scale), (int)Math.Ceiling(40 * tb.Scale))
        : new Size((int)Math.Ceiling(56 * tb.Scale), (int)Math.Ceiling(98 * tb.Scale));

    private static Size Pets(TaskbarInfo tb) => new((int)Math.Ceiling(76 * tb.Scale), (int)Math.Ceiling(40 * tb.Scale));

    private static bool Inside(Rectangle outer, Point p, Size s) => outer.Contains(new Rectangle(p, s));

    private static bool Clear(Point p, Size s, Rectangle bar, List<(int Start, int End)> taken) =>
        taken.All(t => p.X + s.Width <= bar.Left + t.Start || p.X >= bar.Left + t.End);

    // Same steps the app takes: numbers first (leaving room for pets), then pets right after them or elsewhere
    private static (Point Q, Point P) PlaceBoth(TaskbarInfo tb, Size q, Size pets)
    {
        var qp = TaskbarLocator.Place(tb, q, -1, TaskbarLocator.AutoQuotaOffset(tb, q, pets.Width + (int)(10 * tb.Scale)));
        int besideAfter = (int)Math.Round((qp.X + q.Width - tb.Rect.Left) / tb.Scale) + 10;
        var (po, _) = TaskbarLocator.AutoPetOffset(tb, pets, besideAfter, -1, new Rectangle(qp, q));
        return (qp, TaskbarLocator.Place(tb, pets, -1, po));
    }

    private static Size Narrow => new(2 * 54 + 8, 40);

    public static int Run()
    {
        var one = new[] { S("A", 0, 0, 1920, 1080, true) };
        var bottom = new List<(Rectangle, bool)> { (new Rectangle(0, 1032, 1920, 48), true) };

        // --- Spots picked from what Windows reports as taken (widgets, Start, icons, clock) ---

        // Typical Windows 11: widgets on the left, a few centered icons, clock on the right
        var taken = new List<(int Start, int End)> { (0, 110), (690, 1230), (1540, 1920) };
        var tb = Use(one, bottom, -1, gaps: new() { (110, 690), (1230, 1540) });
        var (q, pt) = PlaceBoth(tb, Quota(tb), Pets(tb));
        Check("centered icons: numbers and pets in the free space after widgets",
            Clear(q, Quota(tb), tb.Rect, taken) && Clear(pt, Pets(tb), tb.Rect, taken) && q.X < 690 && pt.X >= q.X + 242, $"numbers x={q.X} pets x={pt.X}");

        // Icons on the left (Windows 10 or changed setting): free space is between the icons and the clock
        taken = new() { (0, 700), (1540, 1920) };
        tb = Use(one, bottom, -1, centered: false, gaps: new() { (700, 1540) });
        (q, pt) = PlaceBoth(tb, Quota(tb), Pets(tb));
        Check("left icons: next to the clock, clear of Start and icons",
            Clear(q, Quota(tb), tb.Rect, taken) && Clear(pt, Pets(tb), tb.Rect, taken) && pt.X + 76 >= 1540 - 20, $"numbers x={q.X} pets x={pt.X}");

        // Crowded taskbar where numbers and pets do not fit together: numbers still avoid icons, pets go to another free stretch
        taken = new() { (0, 110), (300, 1400), (1700, 1920) };
        tb = Use(one, bottom, -1, gaps: new() { (110, 300), (1400, 1700) });
        (q, pt) = PlaceBoth(tb, Quota(tb), Pets(tb));
        Check("crowded: numbers fit in widest free stretch", Clear(q, Quota(tb), tb.Rect, taken), $"numbers x={q.X}");
        Check("crowded: pets in another free stretch", Clear(pt, Pets(tb), tb.Rect, taken), $"pets x={pt.X}");

        // Windows does not report the icons: fall back to simple rules
        tb = Use(one, bottom, -1);
        var size = Quota(tb);
        var p = TaskbarLocator.Place(tb, size, -1, TaskbarLocator.AutoQuotaOffset(tb, size));
        Check("no icon info, centered: left side past widgets", p.X == 122 && Inside(tb.Rect, p, size), $"pos={p}");
        tb = Use(one, bottom, -1, centered: false);
        p = TaskbarLocator.Place(tb, size, -1, TaskbarLocator.AutoQuotaOffset(tb, size));
        Check("no icon info, left icons: right side, clear of clock", p.X > 960 && p.X + size.Width <= TaskbarLocator.UsableRight(tb), $"pos={p}");

        // So crowded that the full strip fits nowhere: the version without bars fits and covers nothing
        taken = new() { (0, 110), (300, 1500), (1700, 1920) };
        tb = Use(one, bottom, -1, gaps: new() { (110, 300), (1500, 1700) });
        p = TaskbarLocator.Place(tb, Quota(tb), -1, TaskbarLocator.AutoQuotaOffset(tb, Quota(tb)));
        var pn = TaskbarLocator.Place(tb, Narrow, -1, TaskbarLocator.AutoQuotaOffset(tb, Narrow));
        Check("very crowded: full strip reported as not fitting", !TaskbarLocator.Fits(tb, p, Quota(tb)), $"x={p.X}");
        Check("very crowded: narrow version fits clear of icons", TaskbarLocator.Fits(tb, pn, Narrow) && Clear(pn, Narrow, tb.Rect, taken), $"x={pn.X}");

        // Even the narrow strip fits nowhere (150%, many pinned apps): the weather button counts as free, Start and icons stay clear
        var big150 = new[] { S("A", 0, 0, 2560, 1440, true) };
        var bar150 = new List<(Rectangle, bool)> { (new Rectangle(0, 1368, 2560, 72), true) };
        var narrow150 = new Size(174, 60);
        tb = Use(big150, bar150, -1, scale: 1.5f, gaps: new() { (0, 16), (82, 233), (1951, 2036) }, widgetsAt: (16, 82));
        p = TaskbarLocator.Place(tb, narrow150, -1, TaskbarLocator.AutoQuotaOffset(tb, narrow150));
        var over = TaskbarLocator.NudgeIntoFree(tb, p, narrow150) ?? TaskbarLocator.LeastCovering(tb, p, narrow150);
        Check("nothing fits: covers weather only, clear of Start, icons and clock",
            over is Point op && Clear(op, narrow150, tb.Rect, new() { (233, 1951), (2036, 2560) }), $"x={over?.X}");

        // Same, but even weather plus free space is too short (seen on this machine at 150%): covers only the edge of Start
        tb = Use(big150, bar150, -1, scale: 1.5f, gaps: new() { (0, 16), (82, 184), (252, 253), (1903, 1988) }, widgetsAt: (16, 82));
        over = TaskbarLocator.LeastCovering(tb, p, narrow150);
        Check("nothing fits at all: covers at most a sliver of Start, never the icons or clock",
            over is Point ol && ol.X == 0 && Clear(ol, narrow150, tb.Rect, new() { (253, 1903), (1988, 2560) }), $"x={over?.X}");

        // No weather button reported: still the spot covering the least
        tb = Use(big150, bar150, -1, scale: 1.5f, widgets: false, gaps: new() { (0, 16), (82, 233), (1951, 2036) });
        over = TaskbarLocator.LeastCovering(tb, p, narrow150);
        Check("nothing fits, no weather button: least covered spot, clear of the icons block",
            over is Point on && Clear(on, narrow150, tb.Rect, new() { (280, 1951), (2036, 2560) }), $"x={over?.X}");

        // Small spaces between every app button (seen on a 150% second screen) are not room to spill over icons
        var spaced = new List<(int, int)> { (0, 15), (81, 200) };
        for (int x = 250; x < 1800; x += 58) spaced.Add((x, x + 10));
        spaced.Add((1865, 1872));
        tb = Use(big150, bar150, -1, scale: 1.5f, gaps: spaced, widgetsAt: (15, 81));
        over = TaskbarLocator.LeastCovering(tb, p, narrow150);
        Check("spaced buttons: stays over weather and free space, clear of Start and icons",
            over is Point os && os.X + 174 <= 250, $"x={over?.X}");

        // Pets never land on the numbers: the only free stretch is taken by the numbers, so pets are hidden
        tb = Use(big150, bar150, -1, scale: 1.5f, gaps: new() { (81, 336), (1951, 2036) }, widgetsAt: (15, 81));
        var quotaAt = new Rectangle(93, 1374, 198, 60);
        var (_, petsFit150) = TaskbarLocator.AutoPetOffset(tb, new Size(114, 60), 214, -1, quotaAt);
        Check("pets: no room beside the numbers, hidden instead of overlapping them", !petsFit150, $"fits={petsFit150}");

        // Pets the user dropped on an icon: slid into the free stretch, clear of the numbers
        tb = Use(one, bottom, -1, gaps: new() { (110, 690), (1230, 1540) });
        var userPets = TaskbarLocator.NudgeIntoFree(tb, TaskbarLocator.Place(tb, Pets(tb), 700, 0), Pets(tb), avoid: new Rectangle(118, 1036, 242, 40));
        Check("pets on an icon: slid next to it, clear of icons and numbers",
            userPets is Point up && Clear(up, Pets(tb), tb.Rect, new() { (0, 110), (118, 360), (690, 1230), (1540, 1920) }), $"x={userPets?.X}");

        // No free place holds the pets: they are not shown
        tb = Use(one, bottom, -1, gaps: new() { (110, 150), (1650, 1700) });
        var (_, petFits) = TaskbarLocator.AutoPetOffset(tb, Pets(tb), -1);
        Check("no room for pets: hidden", !petFits, $"fits={petFits}");

        // A spot picked earlier is kept while it still fits, so the strip does not jump around
        tb = Use(one, bottom, -1, gaps: new() { (110, 690), (1230, 1540) });
        int kept = TaskbarLocator.AutoQuotaOffset(tb, Quota(tb), 0, keep: 1260);
        Check("auto spot kept while it still fits", kept == 1260, $"offset={kept}");

        // A strip the user placed right next to the clock on a busy taskbar: full width would cover icons, narrow does not
        taken = new() { (0, 110), (300, 1560), (1815, 1920) };
        tb = Use(one, bottom, -1, gaps: new() { (110, 300), (1560, 1815) });
        var wideAt = TaskbarLocator.Place(tb, new Size(294, 40), 1548, 0);
        var nudged = TaskbarLocator.NudgeIntoFree(tb, TaskbarLocator.Place(tb, new Size(242, 40), 1548, 0), new Size(242, 40));
        Check("user spot near clock: wide strip detected as covering icons", !TaskbarLocator.Fits(tb, wideAt, new Size(294, 40)), $"x={wideAt.X}");
        Check("user spot near clock: strip slid into the free stretch, clear of icons and clock",
            nudged is Point np && Clear(np, new Size(242, 40), tb.Rect, taken) && Math.Abs(np.X - 1548) < 150, $"x={nudged?.X}");

        // A strip the user placed near the clock must not grow over it when it widens
        tb = Use(one, bottom, -1, centered: false);
        var wide = new Size(294, 40);
        p = TaskbarLocator.Place(tb, wide, 1548, 0);
        Check("wide strip stays left of clock", p.X + wide.Width <= TaskbarLocator.UsableRight(tb), $"right={p.X + wide.Width} limit={TaskbarLocator.UsableRight(tb)}");

        // --- Scaling ---
        var big = new[] { S("A", 0, 0, 2560, 1440, true) };
        tb = Use(big, new() { (new Rectangle(0, 1368, 2560, 72), true) }, -1, scale: 1.5f);
        size = Quota(tb);
        p = TaskbarLocator.Place(tb, size, 200, 0);
        Check("150%: size and saved spot scale", size == new Size(363, 60) && p.X == 300 && p.Y == 1374, $"pos={p} size={size}");

        // --- Monitors ---
        var three = new[] { S("A", 0, 0, 1920, 1080, true), S("B", 1920, 0, 1920, 1080, false), S("C", 3840, 0, 1920, 1080, false) };
        var threeBars = new List<(Rectangle, bool)>
        {
            (new Rectangle(1920, 1032, 1920, 48), false),
            (new Rectangle(3840, 1032, 1920, 48), false),
            (new Rectangle(0, 1032, 1920, 48), true)
        };
        tb = Use(three, threeBars, 2);
        Check("three monitors: third screen", tb.Screen.DeviceName == "C" && tb.Rect.Left == 3840, $"screen={tb.Screen.DeviceName} bar={tb.Rect}");
        tb = Use(three, threeBars, 1);
        Check("three monitors: second screen", tb.Screen.DeviceName == "B" && tb.Rect.Left == 1920, $"screen={tb.Screen.DeviceName} bar={tb.Rect}");

        var two = new[] { S("A", 0, 0, 1920, 1080, true), S("B", 1920, 0, 1920, 1080, false) };
        tb = Use(two, bottom, 1);
        Check("no taskbar on chosen screen: main screen", tb.Screen.DeviceName == "A", $"screen={tb.Screen.DeviceName}");

        // --- Taskbar position ---
        tb = Use(one, new() { (new Rectangle(0, 0, 1920, 48), true) }, -1);
        size = Quota(tb);
        p = TaskbarLocator.Place(tb, size, -1, TaskbarLocator.AutoQuotaOffset(tb, size));
        Check("top taskbar", tb.Edge == TaskbarEdge.Top && p.Y == 4, $"edge={tb.Edge} pos={p}");

        tb = Use(one, new() { (new Rectangle(0, 0, 62, 1080), true) }, -1);
        size = Quota(tb);
        p = TaskbarLocator.Place(tb, size, -1, TaskbarLocator.AutoQuotaOffset(tb, size));
        Check("left taskbar: stacked strip inside", tb.Edge == TaskbarEdge.Left && Inside(tb.Rect, p, size), $"pos={p} size={size}");

        tb = Use(one, new() { (new Rectangle(1858, 0, 62, 1080), true) }, -1);
        size = Quota(tb);
        p = TaskbarLocator.Place(tb, size, -1, TaskbarLocator.AutoQuotaOffset(tb, size));
        Check("right taskbar: stacked strip inside", tb.Edge == TaskbarEdge.Right && Inside(tb.Rect, p, size), $"pos={p}");

        // --- Auto-hide ---
        tb = Use(one, new() { (new Rectangle(0, 1078, 1920, 48), true) }, -1, autoHide: true);
        Check("auto-hide, taskbar tucked away: hide", tb.HiddenNow, $"hidden={tb.HiddenNow}");
        tb = Use(one, bottom, -1, autoHide: true);
        Check("auto-hide, taskbar shown: show", !tb.HiddenNow, $"hidden={tb.HiddenNow}");

        TaskbarLocator.TestOverride = null;
        TaskbarLocator.TestGaps = null;
        Console.WriteLine(_fails == 0 ? "ALL PASS" : $"{_fails} FAILED");
        return _fails == 0 ? 0 : 1;
    }
}
