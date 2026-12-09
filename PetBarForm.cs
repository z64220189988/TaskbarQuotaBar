using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace TaskbarQuotaBar;

internal sealed class PetBarForm : Form
{
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int GWLP_HWNDPARENT = -8;
    private const int WM_WINDOWPOSCHANGING = 0x0046;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const int ULW_ALPHA = 0x00000002;
    private const byte AC_SRC_OVER = 0x00;
    private const byte AC_SRC_ALPHA = 0x01;
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_NOOWNERZORDER = 0x0200;
    private const int MaxPets = 6;

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int CX, CY; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(
        IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    private readonly AppSettings _settings;
    private readonly Action _onVisibilityChanged;
    private readonly List<CatPet> _pets = new();
    private readonly System.Windows.Forms.Timer _animTimer;
    private readonly System.Windows.Forms.Timer _topTimer;
    private readonly ContextMenuStrip _petMenu = new();
    private readonly Form _menuHost;

    private IntPtr _ownerTaskbar = IntPtr.Zero;
    private bool _dragging;
    private bool _dragMoved;
    private Point _dragStartMouse;
    private Point _dragStartFormLoc;
    private int _saveCountdown = 30;
    private bool _hiddenForFullscreen;

    public PetBarForm(AppSettings settings, Action onVisibilityChanged)
    {
        _settings = settings;
        _onVisibilityChanged = onVisibilityChanged;

        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Height = 40;
        Cursor = Cursors.Hand;

        LoadPetsFromSettings();
        Width = CalcPlayfieldWidth();

        _menuHost = new Form
        {
            FormBorderStyle = FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Size = new Size(1, 1),
            Location = new Point(-32000, -32000),
            Opacity = 0
        };
        _menuHost.Show();
        _menuHost.Hide();

        _petMenu.Opening += (_, _) => SetForegroundWindow(_menuHost.Handle);
        _petMenu.Closed += (_, _) =>
        {
            BeginInvoke((Action)EnsureTopMost);
            _ = Task.Delay(60).ContinueWith(_ =>
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)EnsureTopMost);
            });
        };

        MouseDown += OnPetMouseDown;
        MouseMove += OnPetMouseMove;
        MouseUp += OnPetMouseUp;
        MouseDoubleClick += OnPetDoubleClick;
        SystemEvents.DisplaySettingsChanged += (_, _) => { if (IsHandleCreated) BeginInvoke((Action)PositionOnTaskbar); };
        SystemEvents.UserPreferenceChanged += (_, _) => { if (IsHandleCreated) BeginInvoke((Action)RenderLayered); };

        _animTimer = new System.Windows.Forms.Timer { Interval = 180 };
        _animTimer.Tick += OnAnimTick;

        _topTimer = new System.Windows.Forms.Timer { Interval = 450 };
        _topTimer.Tick += (_, _) => EnsureTopMost();
        _topTimer.Start();

        Shown += (_, _) =>
        {
            PositionOnTaskbar();
            RenderLayered();
            if (_settings.ShowCat) _animTimer.Start();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_LAYERED;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_WINDOWPOSCHANGING && m.LParam != IntPtr.Zero)
        {
            var wp = Marshal.PtrToStructure<WINDOWPOS>(m.LParam);
            if ((wp.flags & SWP_NOZORDER) == 0)
            {
                wp.hwndInsertAfter = HWND_TOPMOST;
                Marshal.StructureToPtr(wp, m.LParam, false);
            }
        }
        base.WndProc(ref m);
    }

    public void SetBarVisible(bool show)
    {
        _settings.ShowCat = show;
        _settings.Save();
        _hiddenForFullscreen = false;
        if (show)
        {
            if (!Visible) Show();
            PositionOnTaskbar();
            _animTimer.Start();
            RenderLayered();
        }
        else
        {
            _animTimer.Stop();
            Hide();
        }
    }

    public void SavePetsState()
    {
        _settings.Pets = _pets.Select(p => p.ToConfig()).ToList();
        _settings.Save();
    }

    private void LoadPetsFromSettings()
    {
        _pets.Clear();
        if (_settings.Pets is { Count: > 0 })
        {
            int count = Math.Min(_settings.Pets.Count, MaxPets);
            float w = Math.Max(72, count * 58 + 14);
            for (int i = 0; i < count; i++)
            {
                var p = new CatPet();
                float startX = (i + 0.5f) * (w / count);
                p.LoadFromConfig(_settings.Pets[i], startX);
                _pets.Add(p);
            }
        }
        else
        {
            // Default: start with 1 cute orange cat
            var cat = new CatPet();
            cat.LoadFromConfig(new PetConfig
            {
                Species = (int)PetSpecies.Cat,
                Coat = _settings.CatCoat,
                Hunger = _settings.CatHunger,
                Mood = _settings.CatMood
            }, 36f);
            _pets.Add(cat);
            SavePetsState();
        }
    }

    private int CalcPlayfieldWidth() => Math.Max(76, _pets.Count * 66 + 14);

    private void OnAnimTick(object? sender, EventArgs e)
    {
        if (!Visible || _pets.Count == 0) return;

        var cur = Cursor.Position;
        float fieldW = Width;
        var now = DateTimeOffset.Now;

        foreach (var pet in _pets)
        {
            pet.UpdateGaze(cur.X - (Left + pet.X), cur.Y - (Top + Height / 2f));
            pet.Tick(fieldW);
        }

        // Keep comfortable spacing (no overlapping!) + trigger friendly interaction when meeting
        const float minSpacing = 44f;
        for (int i = 0; i < _pets.Count; i++)
        {
            for (int j = i + 1; j < _pets.Count; j++)
            {
                var a = _pets[i];
                var b = _pets[j];
                float dx = b.X - a.X;
                float dist = MathEx.Abs(dx);

                if (dist < 48f && a.CanSocialize(now) && b.CanSocialize(now))
                {
                    a.StartSocialWith(b, now);
                    b.StartSocialWith(a, now);
                }

                if (dist < minSpacing)
                {
                    float push = (minSpacing - dist) * 0.5f + 0.5f;
                    float dir = dx >= 0 ? 1f : -1f;
                    if (a.Species != PetSpecies.Plant)
                    {
                        a.X = MathEx.Clamp(a.X - dir * push, 22f, Math.Max(26f, fieldW - 22f));
                        if (a.CurrentAction == CatAction.Walking) a.WalkDir = dir >= 0 ? -1 : 1;
                    }
                    if (b.Species != PetSpecies.Plant)
                    {
                        b.X = MathEx.Clamp(b.X + dir * push, 22f, Math.Max(26f, fieldW - 22f));
                        if (b.CurrentAction == CatAction.Walking) b.WalkDir = dir >= 0 ? 1 : -1;
                    }
                }
            }
        }

        if (--_saveCountdown <= 0)
        {
            _saveCountdown = 300; // Save state roughly every ~54s
            SavePetsState();
        }

        RenderLayered();
    }

    private CatPet? FindNearestPet(int localX)
    {
        if (_pets.Count == 0) return null;
        return _pets.OrderBy(p => MathEx.Abs(p.X - localX)).First();
    }

    private void OnPetMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _dragging = true;
        _dragMoved = false;
        _dragStartMouse = Cursor.Position;
        if (GetWindowRect(Handle, out var r))
            _dragStartFormLoc = new Point(r.Left, r.Top);
        else
            _dragStartFormLoc = Location;
    }

    private void OnPetMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var cur = Cursor.Position;
        int dx = cur.X - _dragStartMouse.X;
        int dy = cur.Y - _dragStartMouse.Y;
        if (!_dragMoved && Math.Abs(dx) + Math.Abs(dy) < 4) return;
        _dragMoved = true;

        int newX = _dragStartFormLoc.X + dx;
        int newY = _dragStartFormLoc.Y + dy;
        SetWindowPos(Handle, HWND_TOPMOST, newX, newY, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    private void OnPetMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            var targetPet = FindNearestPet(e.X);
            if (targetPet is not null)
            {
                BuildPetContextMenu(targetPet);
                SetForegroundWindow(_menuHost.Handle);
                _petMenu.Show(Cursor.Position);
            }
            return;
        }

        if (e.Button == MouseButtons.Middle)
        {
            var targetPet = FindNearestPet(e.X);
            if (targetPet is not null)
            {
                targetPet.PlayYarn();
                SavePetsState();
                RenderLayered();
            }
            return;
        }

        if (!_dragging) return;
        _dragging = false;

        if (!_dragMoved)
        {
            var targetPet = FindNearestPet(e.X);
            if (targetPet is not null)
            {
                targetPet.Pet();
                SavePetsState();
                RenderLayered();
            }
            return;
        }

        GetWindowRect(Handle, out var curRect);
        int curLeft = curRect.Left;
        int curTop = curRect.Top;
        var center = new Point(curLeft + Width / 2, curTop + Height / 2);
        var screens = Screen.AllScreens;
        var target = Screen.FromPoint(center);
        int idx = Array.FindIndex(screens, s => s.DeviceName == target.DeviceName);
        if (idx >= 0) _settings.PetScreenIndex = idx;

        int tbLeft = target.Bounds.Left;
        int tbWidth = target.Bounds.Width;
        var tbHwnd = FindTargetTaskbar(target);
        if (tbHwnd != IntPtr.Zero && IsWindow(tbHwnd) && GetWindowRect(tbHwnd, out var tbRect))
        {
            tbLeft = tbRect.Left;
            tbWidth = Math.Max(Width, tbRect.Right - tbRect.Left);
        }

        _settings.PetOffsetX = MathEx.Clamp(curLeft - tbLeft, 0, Math.Max(0, tbWidth - Width));
        _settings.Save();
        PositionOnTaskbar();
    }

    private void OnPetDoubleClick(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var targetPet = FindNearestPet(e.X);
        if (targetPet is not null)
        {
            targetPet.FeedFish();
            SavePetsState();
            RenderLayered();
        }
    }

    private void BuildPetContextMenu(CatPet pet)
    {
        _petMenu.Items.Clear();

        _petMenu.Items.Add(new ToolStripMenuItem(pet.GetCompactHeader()) { Enabled = false });
        _petMenu.Items.Add(new ToolStripSeparator());

        var labels = pet.GetActionLabels();
        _petMenu.Items.Add(labels.feed1, null, (_, _) => { pet.FeedFish(); SavePetsState(); RenderLayered(); });
        _petMenu.Items.Add(labels.feed2, null, (_, _) => { pet.FeedCan(); SavePetsState(); RenderLayered(); });
        _petMenu.Items.Add(labels.play1, null, (_, _) => { pet.PlayYarn(); SavePetsState(); RenderLayered(); });
        _petMenu.Items.Add(labels.play2, null, (_, _) => { pet.PlayFeather(); SavePetsState(); RenderLayered(); });
        _petMenu.Items.Add(labels.extra, null, (_, _) => { pet.BellyRub(); SavePetsState(); RenderLayered(); });
        _petMenu.Items.Add(new ToolStripSeparator());

        // Add another pet: 9 categories -> pick exact breed/color!
        var addMenu = new ToolStripMenuItem($"➕ 新增寵物 ({_pets.Count}/{MaxPets})") { Enabled = _pets.Count < MaxPets };
        foreach (PetSpecies sp in Enum.GetValues(typeof(PetSpecies)))
        {
            var s = sp;
            var catItem = new ToolStripMenuItem($"{CatPet.GetSpeciesEmoji(s)} {CatPet.GetSpeciesName(s)}");
            var variants = CatPet.GetVariants(s);
            for (int vi = 0; vi < variants.Length; vi++)
            {
                int vIdx = vi;
                catItem.DropDownItems.Add(variants[vi], null, (_, _) => AddPet(s, vIdx));
            }
            addMenu.DropDownItems.Add(catItem);
        }
        _petMenu.Items.Add(addMenu);

        // Unified variant/breed switcher for EVERY species (no more cat-only privilege!)
        var currentVariants = CatPet.GetVariants(pet.Species);
        var variantMenu = new ToolStripMenuItem("🎨 換品種／花色");
        for (int vi = 0; vi < currentVariants.Length; vi++)
        {
            int vIdx = vi;
            var item = new ToolStripMenuItem(currentVariants[vi]) { Checked = pet.Variant == vIdx };
            item.Click += (_, _) => { pet.Variant = vIdx; SavePetsState(); RenderLayered(); };
            variantMenu.DropDownItems.Add(item);
        }
        _petMenu.Items.Add(variantMenu);

        // Switch current pet to another category + breed
        var switchMenu = new ToolStripMenuItem("🔄 換成其他寵物");
        foreach (PetSpecies sp in Enum.GetValues(typeof(PetSpecies)))
        {
            var s = sp;
            var catItem = new ToolStripMenuItem($"{CatPet.GetSpeciesEmoji(s)} {CatPet.GetSpeciesName(s)}") { Checked = pet.Species == s };
            var variants = CatPet.GetVariants(s);
            for (int vi = 0; vi < variants.Length; vi++)
            {
                int vIdx = vi;
                var vItem = new ToolStripMenuItem(variants[vi]) { Checked = pet.Species == s && pet.Variant == vIdx };
                vItem.Click += (_, _) =>
                {
                    pet.Species = s;
                    pet.Variant = vIdx;
                    SavePetsState();
                    RenderLayered();
                };
                catItem.DropDownItems.Add(vItem);
            }
            switchMenu.DropDownItems.Add(catItem);
        }
        _petMenu.Items.Add(switchMenu);

        // Screen switch for pet bar independently
        var screenMenu = new ToolStripMenuItem("🖥️ 動物區切換螢幕");
        var screens = Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
        {
            int idx = i;
            var label = screens[i].Primary ? $"螢幕 {i + 1}（主螢幕）" : $"螢幕 {i + 1}（副螢幕）";
            var item = new ToolStripMenuItem(label) { Checked = GetTargetScreenIndex() == idx };
            item.Click += (_, _) =>
            {
                _settings.PetScreenIndex = idx;
                _settings.Save();
                PositionOnTaskbar();
            };
            screenMenu.DropDownItems.Add(item);
        }
        _petMenu.Items.Add(screenMenu);

        if (_pets.Count > 1)
        {
            _petMenu.Items.Add("🗑️ 送走這隻", null, (_, _) => RemovePet(pet));
        }

        _petMenu.Items.Add(new ToolStripSeparator());
        _petMenu.Items.Add("隱藏動物區", null, (_, _) =>
        {
            SetBarVisible(false);
            _onVisibilityChanged();
        });
    }

    private void AddPet(PetSpecies species, int variant = 0)
    {
        if (_pets.Count >= MaxPets) return;
        var p = new CatPet();
        p.LoadFromConfig(new PetConfig { Species = (int)species, Coat = variant, Hunger = 85, Mood = 90 }, CalcPlayfieldWidth() - 28f);
        _pets.Add(p);
        Width = CalcPlayfieldWidth();
        SavePetsState();
        PositionOnTaskbar();
        RenderLayered();
    }

    private void RemovePet(CatPet pet)
    {
        if (_pets.Count <= 1) return;
        _pets.Remove(pet);
        Width = CalcPlayfieldWidth();
        SavePetsState();
        PositionOnTaskbar();
        RenderLayered();
    }

    private int GetTargetScreenIndex()
    {
        var screens = Screen.AllScreens;
        if (_settings.PetScreenIndex >= 0 && _settings.PetScreenIndex < screens.Length)
            return _settings.PetScreenIndex;
        for (int i = 0; i < screens.Length; i++)
            if (!screens[i].Primary) return i;
        return 0;
    }

    private IntPtr FindTargetTaskbar(Screen screen)
    {
        if (screen.Primary) return FindWindow("Shell_TrayWnd", null);
        var sec = FindWindow("Shell_SecondaryTrayWnd", null);
        return sec != IntPtr.Zero ? sec : FindWindow("Shell_TrayWnd", null);
    }

    public void PositionOnTaskbar()
    {
        if (!IsHandleCreated || IsDisposed) return;
        var screens = Screen.AllScreens;
        if (screens.Length == 0) return;

        var screen = screens[GetTargetScreenIndex()];
        var tbHwnd = FindTargetTaskbar(screen);

        int tbLeft, tbTop, tbWidth, tbHeight;
        if (tbHwnd != IntPtr.Zero && IsWindow(tbHwnd) && GetWindowRect(tbHwnd, out var rect))
        {
            tbLeft = rect.Left;
            tbTop = rect.Top;
            tbWidth = Math.Max(Width, rect.Right - rect.Left);
            tbHeight = rect.Bottom - rect.Top;
            if (tbHeight < 30 || tbHeight > 120) tbHeight = 48;
            if (_ownerTaskbar != tbHwnd)
            {
                SetWindowLongPtr(Handle, GWLP_HWNDPARENT, tbHwnd);
                _ownerTaskbar = tbHwnd;
            }
        }
        else
        {
            tbLeft = screen.Bounds.Left;
            tbWidth = screen.Bounds.Width;
            tbHeight = screen.Bounds.Height - screen.WorkingArea.Height;
            if (tbHeight < 30 || tbHeight > 100) tbHeight = 48;
            tbTop = screen.Bounds.Bottom - tbHeight;
        }

        int absX = tbLeft + MathEx.Clamp(_settings.PetOffsetX, 0, Math.Max(0, tbWidth - Width));
        int absY = tbTop + Math.Max(0, (tbHeight - Height) / 2);

        SetWindowPos(Handle, HWND_TOPMOST, absX, absY, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
    }

    private void EnsureTopMost()
    {
        if (!IsHandleCreated || IsDisposed || _dragging || !_settings.ShowCat) return;
        var screens = Screen.AllScreens;
        if (screens.Length > 0)
        {
            var screen = screens[GetTargetScreenIndex()];
            bool fs = FullscreenDetector.IsScreenFullscreen(screen, Handle);
            if (fs)
            {
                if (!_hiddenForFullscreen)
                {
                    _hiddenForFullscreen = true;
                    _animTimer.Stop();
                    ShowWindow(Handle, SW_HIDE);
                }
                return;
            }
            if (_hiddenForFullscreen)
            {
                _hiddenForFullscreen = false;
                ShowWindow(Handle, SW_SHOWNOACTIVATE);
                PositionOnTaskbar();
                _animTimer.Start();
                RenderLayered();
                return;
            }
        }
        if (Visible)
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    private static bool IsLightTaskbar()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("SystemUsesLightTheme") is int i) return i == 1;
        }
        catch { }
        return false;
    }

    private void RenderLayered()
    {
        if (!Visible || !IsHandleCreated || IsDisposed) return;

        bool isLight = IsLightTaskbar();
        using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.FromArgb(1, 0, 0, 0));

            foreach (var pet in _pets)
            {
                pet.Draw(g, Height, isLight);
            }
        }

        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr oldBitmap = SelectObject(memDc, hBitmap);
        try
        {
            var size = new SIZE { CX = Width, CY = Height };
            var srcPt = new POINT { X = 0, Y = 0 };
            var blend = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AC_SRC_ALPHA
            };
            UpdateLayeredWindow(Handle, screenDc, IntPtr.Zero, ref size, memDc, ref srcPt, 0, ref blend, ULW_ALPHA);
        }
        finally
        {
            SelectObject(memDc, oldBitmap);
            DeleteObject(hBitmap);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animTimer.Dispose();
            _topTimer.Dispose();
            _petMenu.Dispose();
            _menuHost.Dispose();
        }
        base.Dispose(disposing);
    }
}
