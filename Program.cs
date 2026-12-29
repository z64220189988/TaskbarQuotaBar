using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace TaskbarQuotaBar;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;

        if (args.Any(a => a.Equals("--test-fetch", StringComparison.OrdinalIgnoreCase)))
        {
            return RunFetchTest(args).GetAwaiter().GetResult();
        }

        if (args.Any(a => a.Equals("--test-update", StringComparison.OrdinalIgnoreCase)))
        {
            return RunUpdateTest().GetAwaiter().GetResult();
        }

        if (args.Any(a => a.Equals("--sign-in", StringComparison.OrdinalIgnoreCase)))
        {
            // Same sign-in as clicking the bar, from the command line (for checking it works)
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            var r = ClaudeAuth.SignInWithBrowserAsync(http, TimeSpan.FromMinutes(5)).GetAwaiter().GetResult();
            Console.WriteLine($"SIGNIN: ok={r.Ok} account={r.AccountUuid} email={r.Email} err={r.Error}");
            return r.Ok ? 0 : 1;
        }

        if (args.Any(a => a.Equals("--test-layout", StringComparison.OrdinalIgnoreCase)))
        {
            return LayoutTest.Run();
        }

        int renderIdx = Array.FindIndex(args, a => a.Equals("--test-render", StringComparison.OrdinalIgnoreCase));
        if (renderIdx >= 0)
        {
            var dir = renderIdx + 1 < args.Length ? args[renderIdx + 1] : Path.Combine(Path.GetTempPath(), "TaskbarQuotaBar-render");
            return QuotaBarForm.RenderTest(dir);
        }

        using var mutex = new Mutex(true, "Local\\TaskbarQuotaBar_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            return 0;
        }

        NativeDpi.EnablePerMonitorV2();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new QuotaBarForm());
        return 0;
    }

    private static async Task<int> RunUpdateTest()
    {
        var res = await AppUpdater.CheckLatestAsync();
        Console.WriteLine($"UPDATE: ok={res.Ok} current={res.CurrentVersion} latest={res.LatestVersion ?? "null"} hasUpdate={res.HasUpdate} url={res.DownloadUrl ?? "null"} sha={res.Sha256Url ?? "null"} err={res.Error}");
        return res.Ok ? 0 : 1;
    }

    private static async Task<int> RunFetchTest(string[] args)
    {
        // --account <uuid> pretends Claude switched to that account
        int ai = Array.FindIndex(args, a => a.Equals("--account", StringComparison.OrdinalIgnoreCase));
        if (ai >= 0 && ai + 1 < args.Length) ClaudeAuth.OverrideAccountUuid = args[ai + 1];

        var fetcher = new QuotaFetcher();
        var claude = await fetcher.FetchClaudeAsync();
        var ag = await fetcher.FetchAntigravityAsync();

        Console.WriteLine($"CLAUDE: ok={claude.Ok} account={claude.AccountId ?? "null"} email={claude.Email ?? "null"} needsLogin={claude.NeedsLogin} 5h={claude.FiveHourPercent?.ToString("0.0") ?? "null"}% 7d={claude.SevenDayPercent?.ToString("0.0") ?? "null"}% err={claude.Error}");
        Console.WriteLine($"ANTIGRAVITY: ok={ag.Ok} email={ag.Email} 5h={ag.FiveHourPercent?.ToString("0.0") ?? "null"}% 7d={ag.SevenDayPercent?.ToString("0.0") ?? "null"}% 3p5h={ag.ExtraFiveHourPercent?.ToString("0.0") ?? "null"}% 3p7d={ag.ExtraSevenDayPercent?.ToString("0.0") ?? "null"}% err={ag.Error}");
        return (claude.Ok && ag.Ok) ? 0 : 1;
    }
}

internal sealed class ProviderQuota
{
    public bool Ok { get; set; }
    public double? FiveHourPercent { get; set; }
    public DateTimeOffset? FiveHourReset { get; set; }
    public double? SevenDayPercent { get; set; }
    public DateTimeOffset? SevenDayReset { get; set; }
    public double? ExtraFiveHourPercent { get; set; }
    public double? ExtraSevenDayPercent { get; set; }
    public string? Email { get; set; }
    public string? AccountId { get; set; }
    public bool NeedsLogin { get; set; }
    public string? Error { get; set; }
    public bool IsRateLimited { get; set; }
    public int? RetryAfterSeconds { get; set; }
    public bool IsCachedFallback { get; set; }
    public DateTimeOffset FetchedAt { get; set; } = DateTimeOffset.Now;
}

internal sealed class AppSettings
{
    public int ScreenIndex { get; set; } = -1;     // -1 = main screen
    public int OffsetX { get; set; } = -1;         // along a horizontal taskbar, 100%-scale px; -1 = free spot picked automatically
    public int OffsetY { get; set; } = -1;         // along a side taskbar, 100%-scale px; -1 = automatic
    public bool OffsetsLogical { get; set; }       // false = offsets saved by 1.0.4 or older, in screen pixels
    public bool AutoStart { get; set; } = true;
    public bool ShowRemaining { get; set; } = false;
    public bool VerticalPerProvider { get; set; } = true;
    public bool ShowCat { get; set; } = true;
    public int PetScreenIndex { get; set; } = -1;  // independent screen for pet bar
    public int PetOffsetX { get; set; } = -1;      // -1 = beside the quota bar
    public List<PetConfig>? Pets { get; set; }
    // Legacy single-cat fields kept for seamless migration
    public int CatCoat { get; set; } = 0;
    public double CatHunger { get; set; } = 85.0;
    public double CatMood { get; set; } = 85.0;

    // true when loaded from an existing settings file (an upgrade), false on a first run
    [System.Web.Script.Serialization.ScriptIgnore]
    public bool FromFile { get; private set; }

    private static string SettingsPath =>

        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarQuotaBar", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var loaded = JsonEx.Deserialize<AppSettings>(json);
                if (loaded is not null)
                {
                    loaded.FromFile = true;
                    return loaded;
                }
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonEx.Serialize(this));
        }
        catch { }
    }
}

internal sealed class QuotaFetcher
{
    private readonly HttpClient _http;
    private readonly HttpClient _insecureLocalHttp;

    static QuotaFetcher()
    {
        ServicePointManager.ServerCertificateValidationCallback = (sender, _, _, sslErrors) =>
        {
            if (sslErrors == System.Net.Security.SslPolicyErrors.None) return true;
            if (sender is HttpWebRequest req && req.RequestUri.IsLoopback) return true;
            return false;
        };
    }

    public QuotaFetcher()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        _insecureLocalHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
    }

    public async Task<ProviderQuota> FetchClaudeAsync()
    {
        ClaudeAccount? account = null;
        try
        {
            // Always fetch for the account Claude is using right now, never for an older login
            var tok = await ClaudeAuth.GetAccessTokenAsync(_http, forceRefresh: false);
            account = tok.Account;
            if (string.IsNullOrWhiteSpace(tok.Token))
            {
                return new ProviderQuota { Ok = false, NeedsLogin = tok.NeedsLogin, IsRateLimited = tok.RateLimited, AccountId = account?.Uuid, Email = account?.Email, Error = tok.Error ?? ClaudeAuth.NotLoggedInMessage(account?.Email) };
            }

            var (resp, body) = await SendClaudeUsageAsync(tok.Token!);
            if (resp.StatusCode == HttpStatusCode.Unauthorized)
            {
                resp.Dispose();
                tok = await ClaudeAuth.GetAccessTokenAsync(_http, forceRefresh: true);
                account = tok.Account ?? account;
                if (string.IsNullOrWhiteSpace(tok.Token))
                {
                    return new ProviderQuota { Ok = false, NeedsLogin = tok.NeedsLogin, IsRateLimited = tok.RateLimited, AccountId = account?.Uuid, Email = account?.Email, Error = tok.Error ?? ClaudeAuth.NotLoggedInMessage(account?.Email) };
                }
                (resp, body) = await SendClaudeUsageAsync(tok.Token!);
            }

            using var _ = resp;
            if (!resp.IsSuccessStatusCode)
            {
                int status = (int)resp.StatusCode;
                int? retrySec = null;
                if (resp.Headers.RetryAfter?.Delta is TimeSpan delta)
                    retrySec = Math.Max(60, (int)Math.Ceiling(delta.TotalSeconds));
                else if (resp.Headers.RetryAfter?.Date is DateTimeOffset date)
                    retrySec = Math.Max(60, (int)Math.Ceiling((date - DateTimeOffset.Now).TotalSeconds));

                return new ProviderQuota
                {
                    Ok = false,
                    AccountId = account?.Uuid,
                    Email = account?.Email,
                    IsRateLimited = status == 429,
                    RetryAfterSeconds = retrySec,
                    Error = status == 429 ? L.T("暫時限流 (HTTP 429)", "Rate limited (HTTP 429)") : $"HTTP {status}"
                };
            }

            var root = JsonEx.ParseObject(body);
            if (root is null)
            {
                return new ProviderQuota { Ok = false, AccountId = account?.Uuid, Email = account?.Email, Error = L.T("回傳格式異常", "Unexpected response") };
            }

            var q = new ProviderQuota { Ok = true, FetchedAt = DateTimeOffset.Now, AccountId = account?.Uuid, Email = account?.Email };
            var fh = JsonEx.GetObject(root, "five_hour");
            if (fh is not null)
            {
                q.FiveHourPercent = JsonEx.GetDouble(fh, "utilization");
                q.FiveHourReset = JsonEx.GetDate(fh, "resets_at");
            }
            var sd = JsonEx.GetObject(root, "seven_day");
            if (sd is not null)
            {
                q.SevenDayPercent = JsonEx.GetDouble(sd, "utilization");
                q.SevenDayReset = JsonEx.GetDate(sd, "resets_at");
            }
            return q;
        }
        catch (Exception ex)
        {
            return new ProviderQuota { Ok = false, AccountId = account?.Uuid, Email = account?.Email, Error = ex.Message };
        }
    }

    private async Task<(HttpResponseMessage Resp, string Body)> SendClaudeUsageAsync(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/api/oauth/usage");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("anthropic-beta", "oauth-2025-04-20");
        req.Headers.UserAgent.ParseAdd($"TaskbarQuotaBar/{AppUpdater.CurrentVersion}");
        var resp = await HttpGuard.SendAsync(_http, req);
        var body = await resp.Content.ReadAsStringAsync();
        return (resp, body);
    }

    public async Task<ProviderQuota> FetchAntigravityAsync()
    {
        try
        {
            var hubFiles = FindAntigravityHubFiles();
            if (hubFiles.Count == 0)
            {
                return new ProviderQuota { Ok = false, Error = L.T("Antigravity 沒有開", "Antigravity is not running") };
            }

            foreach (var file in hubFiles)
            {
                Dictionary<string, object>? hub;
                try
                {
                    hub = JsonEx.ParseObject(File.ReadAllText(file));
                }
                catch { continue; }

                if (hub is null) continue;
                var pid = JsonEx.GetInt(hub, "pid") ?? 0;
                var csrf = JsonEx.GetString(hub, "csrfToken");
                if (pid <= 0 || string.IsNullOrWhiteSpace(csrf) || !IsProcessAlive(pid)) continue;

                var ports = new List<(string scheme, int port)>();
                var httpPort = JsonEx.GetInt(hub, "httpPort") ?? 0;
                var httpsPort = JsonEx.GetInt(hub, "httpsPort") ?? 0;
                if (httpPort > 0) ports.Add(("http", httpPort));
                if (httpsPort > 0) ports.Add(("https", httpsPort));

                foreach (var (scheme, port) in ports)
                {
                    var result = await QueryAntigravityDaemonAsync(scheme, port, csrf!);
                    if (result is not null) return result;
                }
            }

            return new ProviderQuota { Ok = false, Error = L.T("Antigravity 沒有回應", "Antigravity is not responding") };
        }
        catch (Exception ex)
        {
            return new ProviderQuota { Ok = false, Error = ex.Message };
        }
    }

    private async Task<ProviderQuota?> QueryAntigravityDaemonAsync(string scheme, int port, string csrf)
    {
        var payload = "{\"metadata\":{\"ideName\":\"antigravity\",\"extensionName\":\"taskbar-quota-bar\",\"locale\":\"en\"}}";
        var summaryJson = await PostDaemonRpcAsync(scheme, port, csrf, "RetrieveUserQuotaSummary", payload);
        var statusJson = await PostDaemonRpcAsync(scheme, port, csrf, "GetUserStatus", payload);

        if (summaryJson is null && statusJson is null) return null;

        var q = new ProviderQuota { Ok = false, FetchedAt = DateTimeOffset.Now };

        if (statusJson is not null)
        {
            var statusRoot = JsonEx.ParseObject(statusJson);
            q.Email = JsonEx.GetString(JsonEx.GetObject(statusRoot, "userStatus"), "email");
        }

        if (summaryJson is not null)
        {
            var root = JsonEx.ParseObject(summaryJson);
            var groups = JsonEx.GetArray(JsonEx.GetObject(root, "response"), "groups") ?? JsonEx.GetArray(root, "groups");
            if (groups is not null)
            {
                foreach (var gNode in groups)
                {
                    if (gNode is not Dictionary<string, object> group) continue;
                    var displayName = JsonEx.GetString(group, "displayName") ?? "";
                    var buckets = JsonEx.GetArray(group, "buckets");
                    if (buckets is null) continue;

                    foreach (var bNode in buckets)
                    {
                        if (bNode is not Dictionary<string, object> b) continue;
                        var id = JsonEx.GetString(b, "bucketId") ?? "";
                        var window = JsonEx.GetString(b, "window") ?? "";
                        var remaining = JsonEx.GetDouble(b, "remainingFraction");
                        if (remaining is null || remaining < 0 || remaining > 1) continue;
                        var used = MathEx.Clamp((1.0 - remaining.Value) * 100.0, 0.0, 100.0);
                        var reset = JsonEx.GetDate(b, "resetTime");

                        if (id == "gemini-5h" || (displayName == "Gemini Models" && window.Equals("5h", StringComparison.OrdinalIgnoreCase)))
                        {
                            q.FiveHourPercent = used;
                            q.FiveHourReset = reset;
                            q.Ok = true;
                        }
                        else if (id == "gemini-weekly" || (displayName == "Gemini Models" && window.Equals("weekly", StringComparison.OrdinalIgnoreCase)))
                        {
                            q.SevenDayPercent = used;
                            q.SevenDayReset = reset;
                            q.Ok = true;
                        }
                        else if (id == "3p-5h" || (displayName == "Claude and GPT models" && window.Equals("5h", StringComparison.OrdinalIgnoreCase)))
                        {
                            q.ExtraFiveHourPercent = used;
                        }
                        else if (id == "3p-weekly" || (displayName == "Claude and GPT models" && window.Equals("weekly", StringComparison.OrdinalIgnoreCase)))
                        {
                            q.ExtraSevenDayPercent = used;
                        }
                    }
                }
            }
        }

        return q.Ok ? q : null;
    }

    private async Task<string?> PostDaemonRpcAsync(string scheme, int port, string csrf, string method, string jsonPayload)
    {
        try
        {
            var url = $"{scheme}://127.0.0.1:{port}/exa.language_server_pb.LanguageServerService/{method}";
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(jsonPayload, Encoding.UTF8, "application/json")
            };
            req.Headers.Add("Connect-Protocol-Version", "1");
            req.Headers.Add("X-Codeium-Csrf-Token", csrf);

            using var resp = await HttpGuard.SendAsync(_insecureLocalHttp, req);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsStringAsync();
        }
        catch
        {
            return null;
        }
    }

    // Test mode only: pretend Antigravity is not installed
    public static bool PretendNoAntigravity { get; set; }

    private static string[] AntigravityDaemonDirs => PretendNoAntigravity ? new string[0] : new[]
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "antigravity", "daemon"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Antigravity", "daemon"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Antigravity", "daemon")
    };

    // Antigravity has run on this computer at least once (its daemon folder stays after it closes)
    public static bool AntigravityLooksInstalled => AntigravityDaemonDirs.Any(Directory.Exists);

    private static List<string> FindAntigravityHubFiles()
    {
        var files = new List<FileInfo>();
        foreach (var d in AntigravityDaemonDirs)
        {
            if (!Directory.Exists(d)) continue;
            try
            {
                files.AddRange(new DirectoryInfo(d).GetFiles("hub_*.json"));
            }
            catch { }
        }

        return files.OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName).ToList();
    }

    private static bool IsProcessAlive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch
        {
            return false;
        }
    }
}

internal sealed class QuotaBarForm : Form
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
    private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "TaskbarQuotaBar";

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

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private const int SW_HIDE = 0;
    private const int SW_SHOWNOACTIVATE = 4;

    private QuotaFetcher _fetcher = new();
    // Longest a whole Claude or Antigravity fetch may take, sign-in renewals and retries included
    private static readonly TimeSpan s_fetchLimit = TimeSpan.FromSeconds(80);
    private readonly AppSettings _settings;
    private readonly PetBarForm _petBar;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly System.Windows.Forms.Timer _attachTimer;
    private readonly ToolTip _toolTip;
    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _menu;
    private readonly Form _menuHost;
    private ToolStripMenuItem? _showPetMenuItem;
    private ToolStripMenuItem? _updateMenuItem;
    private UpdateCheckResult? _pendingUpdate;
    private bool _isCheckingUpdate;

    private ProviderQuota _claude = new();
    private ProviderQuota _antigravity = new();
    private DateTimeOffset _nextClaudePoll = DateTimeOffset.MinValue;
    private int _claudeBackoffMinutes = 5;
    private IntPtr _attachedTaskbar = IntPtr.Zero;
    private bool _dragging;
    private bool _dragMoved;
    private Point _dragStartMouse;
    private Point _dragStartFormLoc;
    private bool _isFetching;
    private bool _hidden;
    private TaskbarInfo? _tb;

    public QuotaBarForm()
    {
        _settings = AppSettings.Load();
        MigrateOldOffsets();
        _claude = LoadClaudeCache(ClaudeAuth.ReadCurrentAccount()) ?? new ProviderQuota();
        ClearPassedWindows(_claude);
        ApplyAutoStart(_settings.AutoStart);
        StartMenuShortcut.Ensure();

        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        _tb = TaskbarLocator.Find(_settings.ScreenIndex);
        Size = PhysicalSize(_tb);
        BackColor = Color.FromArgb(28, 28, 28);
        Cursor = Cursors.Hand;

        _toolTip = new ToolTip
        {
            InitialDelay = 250,
            ReshowDelay = 150,
            AutoPopDelay = 12000,
            ShowAlways = true
        };

        _petBar = new PetBarForm(_settings, () =>
        {
            if (_showPetMenuItem is not null) _showPetMenuItem.Checked = _settings.ShowCat;
        }, () => (_hidden || !IsHandleCreated ? Rectangle.Empty : Bounds, _tb?.Screen.DeviceName));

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

        _menu = BuildContextMenu();
        _menu.Opening += (_, _) => SetForegroundWindow(_menuHost.Handle);
        _menu.Closed += (_, _) =>
        {
            BeginInvoke((Action)EnsureAttached);
            _ = Task.Delay(60).ContinueWith(_ =>
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)EnsureAttached);
            });
        };

        _trayIcon = new NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = $"TaskbarQuotaBar v{AppUpdater.CurrentVersion}",
            Visible = true,
            ContextMenuStrip = _menu
        };
        _trayIcon.DoubleClick += (_, _) => _ = RefreshQuotasAsync(forceClaude: true);
        _trayIcon.BalloonTipClicked += (_, _) =>
        {
            if (_pendingUpdate is not null && _pendingUpdate.HasUpdate)
            {
                _ = PromptAndApplyUpdateAsync(_pendingUpdate);
            }
        };

        MouseDown += OnBarMouseDown;
        MouseMove += OnBarMouseMove;
        MouseUp += OnBarMouseUp;
        SystemEvents.DisplaySettingsChanged += (_, _) => BeginInvoke((Action)AttachAndPosition);
        // Windows reported different free space on the taskbar (icons opened or closed): re-pick spots
        TaskbarLocator.GapsChanged += () =>
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)(() => { if (!_dragging) AttachAndPosition(); }));
        };
        WatchClaudeLogin();
        SystemEvents.UserPreferenceChanged += (_, _) => BeginInvoke((Action)RenderLayered);

        _pollTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
        _pollTimer.Tick += (_, _) =>
        {
            _ = RefreshQuotasAsync();
            // Both automatic and dragged spots are checked again as app icons come and go
            if (!_hidden && !_dragging) AttachAndPosition();
        };
        _pollTimer.Start();

        _attachTimer = new System.Windows.Forms.Timer { Interval = 450 };
        _attachTimer.Tick += (_, _) => EnsureAttached();
        _attachTimer.Start();

        Shown += (_, _) =>
        {
            if (_settings.ShowCat) _petBar.SetBarVisible(true);
            AttachAndPosition();
            RenderLayered();
            _ = RefreshQuotasAsync();
            _ = StartupCheckUpdateAsync();
            ShowFailedUpdateNotice();
        };
    }

    // Settings from 1.0.4 and older: "-1" meant the first non-main screen, and positions were screen pixels.
    // Turn both into what 1.0.5 means, once, so an upgrade leaves everything where it was.
    private void MigrateOldOffsets()
    {
        if (_settings.OffsetsLogical) return;
        if (_settings.FromFile)
        {
            var screens = TaskbarLocator.AllScreens();
            int oldAuto = Math.Max(0, Array.FindIndex(screens, s => !s.Primary));
            if (_settings.ScreenIndex < 0) _settings.ScreenIndex = oldAuto;
            if (_settings.PetScreenIndex < 0) _settings.PetScreenIndex = oldAuto;
            if (_settings.OffsetX >= 0)
                _settings.OffsetX = (int)Math.Round(_settings.OffsetX / TaskbarLocator.Find(_settings.ScreenIndex).Scale);
            if (_settings.PetOffsetX >= 0)
                _settings.PetOffsetX = (int)Math.Round(_settings.PetOffsetX / TaskbarLocator.Find(_settings.PetScreenIndex).Scale);
        }
        _settings.OffsetsLogical = true;
        _settings.Save();
    }

    private FileSystemWatcher? _loginWatcher;

    // Each time the CLI signs in, keep a copy of that account's login right away
    // (signing in to several accounts in a row would otherwise only keep the last one)
    private void WatchClaudeLogin()
    {
        try
        {
            var dir = ClaudePaths.ConfigDir;
            if (!Directory.Exists(dir)) return;
            _loginWatcher = new FileSystemWatcher(dir, ".credentials.json") { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
            FileSystemEventHandler onChange = (_, _) => Task.Delay(500).ContinueWith(_ => ClaudeAuth.RememberFileLogin());
            _loginWatcher.Changed += onChange;
            _loginWatcher.Created += onChange;
            _loginWatcher.Renamed += (_, _) => Task.Delay(500).ContinueWith(_ => ClaudeAuth.RememberFileLogin());
            _loginWatcher.EnableRaisingEvents = true;
        }
        catch { }
    }

    private void ShowFailedUpdateNotice()
    {
        var reason = AppUpdater.TakeFailedUpdateReason();
        if (reason is null) return;
        _trayIcon.ShowBalloonTip(10000, L.T("更新失敗", "Update failed"), reason, ToolTipIcon.Warning);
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

    private static void WriteDiag(string msg)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarQuotaBar");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "diag.log");
            // Start over once it grows past 256 KB so it never piles up
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
            File.AppendAllText(path, $"[{DateTime.Now:MM-dd HH:mm:ss}] {msg}\r\n");
        }
        catch { }
    }

    private static readonly HttpClient s_loginHttp = new() { Timeout = TimeSpan.FromSeconds(30) };
    private bool _signingIn;

    // Opens Claude's sign-in page in the browser; once approved, that account's numbers show and later
    // switches to it in the Claude desktop app are followed with nothing else to do
    private async Task SignInClaudeAsync()
    {
        if (_signingIn) return;
        _signingIn = true;
        try
        {
            WriteDiag("sign-in started");
            var r = await ClaudeAuth.SignInWithBrowserAsync(s_loginHttp, TimeSpan.FromMinutes(5));
            WriteDiag($"sign-in ok={r.Ok} err={r.Error}");
            var current = ClaudeAuth.ReadCurrentAccount();
            string msg;
            var icon = ToolTipIcon.Info;
            if (!r.Ok)
            {
                msg = r.Error ?? L.T("登入失敗", "Sign-in failed");
                icon = ToolTipIcon.Warning;
            }
            else if (current is not null && current.Uuid != r.AccountUuid)
            {
                var other = r.Email ?? L.T("另一個帳號", "another account");
                var want = current.Email ?? L.T("Claude 目前用的帳號", "the account Claude uses now");
                msg = L.T($"登入的是 {other}，不是 {want}。請在瀏覽器的 Claude 網頁切到 {want}，再點一次額度條",
                    $"Signed in {other}, not {want}. Switch to {want} on the Claude website, then click the bar again");
                icon = ToolTipIcon.Warning;
            }
            else msg = L.T($"已登入 {r.Email ?? current?.Email}", $"Signed in {r.Email ?? current?.Email}");
            _trayIcon.ShowBalloonTip(8000, "Claude", msg, icon);
            await RefreshQuotasAsync(forceClaude: true);
        }
        finally
        {
            _signingIn = false;
        }
    }

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        menu.Items.Add(L.T("立即重新整理", "Refresh now"), null, (_, _) => _ = RefreshQuotasAsync(forceClaude: true));
        menu.Items.Add(L.T("登入目前的 Claude 帳號", "Sign in current Claude account"), null, (_, _) => _ = SignInClaudeAsync());

        var remainingItem = new ToolStripMenuItem(L.T("顯示剩餘 %（否則顯示已用 %）", "Show remaining % (otherwise used %)"))
        {
            CheckOnClick = true,
            Checked = _settings.ShowRemaining
        };
        remainingItem.CheckedChanged += (_, _) =>
        {
            _settings.ShowRemaining = remainingItem.Checked;
            _settings.Save();
            UpdateTooltip();
            RenderLayered();
        };
        menu.Items.Add(remainingItem);

        var layoutItem = new ToolStripMenuItem(L.T("同 AI 上下排（取消為左右排）", "Stack each AI vertically (off = side by side)"))
        {
            CheckOnClick = true,
            Checked = _settings.VerticalPerProvider
        };
        layoutItem.CheckedChanged += (_, _) =>
        {
            _settings.VerticalPerProvider = layoutItem.Checked;
            _settings.Save();
            RenderLayered();
        };
        menu.Items.Add(layoutItem);

        _showPetMenuItem = new ToolStripMenuItem(L.T("顯示動物區", "Show pets"))
        {
            CheckOnClick = true,
            Checked = _settings.ShowCat
        };
        _showPetMenuItem.CheckedChanged += (_, _) =>
        {
            _petBar.SetBarVisible(_showPetMenuItem.Checked);
        };
        menu.Items.Add(_showPetMenuItem);
        menu.Items.Add(new ToolStripSeparator());

        var screenMenu = new ToolStripMenuItem(L.T("切換螢幕", "Move to screen"));
        screenMenu.DropDownOpening += (_, _) =>
        {
            screenMenu.DropDownItems.Clear();
            var screens = TaskbarLocator.AllScreens();
            for (int i = 0; i < screens.Length; i++)
            {
                int idx = i;
                var label = ScreenLabel(screens, i);
                var item = new ToolStripMenuItem(label)
                {
                    Checked = GetTargetScreenIndex() == idx
                };
                item.Click += (_, _) =>
                {
                    _settings.ScreenIndex = idx;
                    _settings.Save();
                    AttachAndPosition();
                };
                screenMenu.DropDownItems.Add(item);
            }
        };
        menu.Items.Add(screenMenu);
        menu.Items.Add(new ToolStripSeparator());

        var autoStartItem = new ToolStripMenuItem(L.T("開機自動啟動", "Start with Windows"))
        {
            CheckOnClick = true,
            Checked = _settings.AutoStart
        };
        autoStartItem.CheckedChanged += (_, _) =>
        {
            _settings.AutoStart = autoStartItem.Checked;
            _settings.Save();
            ApplyAutoStart(_settings.AutoStart);
        };
        menu.Items.Add(autoStartItem);
        menu.Items.Add(new ToolStripSeparator());

        _updateMenuItem = new ToolStripMenuItem(CheckUpdateLabel);
        _updateMenuItem.Click += (_, _) => _ = ManualCheckUpdateAsync();
        menu.Items.Add(_updateMenuItem);
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(L.T("結束", "Exit"), null, (_, _) =>
        {
            _petBar.SavePetsState();
            _petBar.Close();
            _trayIcon.Visible = false;
            Application.Exit();
        });

        return menu;
    }

    private async Task StartupCheckUpdateAsync()
    {
        try
        {
            await Task.Delay(4000);
            var res = await AppUpdater.CheckLatestAsync();
            if (!res.Ok || !res.HasUpdate || IsDisposed) return;

            _pendingUpdate = res;
            if (IsHandleCreated && !IsDisposed)
            {
                BeginInvoke((Action)(() =>
                {
                    if (_updateMenuItem is not null)
                        _updateMenuItem.Text = NewVersionLabel(res.LatestVersion);
                    // Say up front when this copy cannot be replaced, instead of offering a one-click update that will fail
                    bool canUpdate = AppUpdater.CanUpdateInPlace();
                    _trayIcon.ShowBalloonTip(
                        8000,
                        L.T("TaskbarQuotaBar 有新版本", "TaskbarQuotaBar update available"),
                        canUpdate
                            ? L.T($"發現新版 v{res.LatestVersion}（目前 v{res.CurrentVersion}），點這裡或右鍵選單就能更新", $"Version {res.LatestVersion} is available (you have {res.CurrentVersion}). Click here or use the right-click menu to update.")
                            : L.T($"發現新版 v{res.LatestVersion}。", $"Version {res.LatestVersion} is available. ") + AppUpdater.ReadOnlyFolderMessage,
                        canUpdate ? ToolTipIcon.Info : ToolTipIcon.Warning);
                }));
            }
        }
        catch { }
    }

    private async Task ManualCheckUpdateAsync()
    {
        if (_isCheckingUpdate) return;
        _isCheckingUpdate = true;
        try
        {
            if (_updateMenuItem is not null)
                _updateMenuItem.Text = L.T("正在檢查更新...", "Checking for updates...");

            var res = await AppUpdater.CheckLatestAsync();
            if (!res.Ok)
            {
                if (_updateMenuItem is not null)
                    _updateMenuItem.Text = CheckUpdateLabel;
                MessageBox.Show(L.T($"檢查更新失敗：{res.Error}", $"Could not check for updates: {res.Error}"), "TaskbarQuotaBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!res.HasUpdate)
            {
                _pendingUpdate = null;
                if (_updateMenuItem is not null)
                    _updateMenuItem.Text = CheckUpdateLabel;
                MessageBox.Show(L.T($"目前已是最新版本 (v{res.CurrentVersion})。", $"You have the latest version ({res.CurrentVersion})."), "TaskbarQuotaBar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _pendingUpdate = res;
            if (_updateMenuItem is not null)
                _updateMenuItem.Text = NewVersionLabel(res.LatestVersion);
            await PromptAndApplyUpdateAsync(res);
        }
        finally
        {
            _isCheckingUpdate = false;
        }
    }

    private async Task PromptAndApplyUpdateAsync(UpdateCheckResult info)
    {
        if (!AppUpdater.CanUpdateInPlace())
        {
            MessageBox.Show(AppUpdater.ReadOnlyFolderMessage + "\n" + Path.GetDirectoryName(NativeDpi.GetCurrentExePath()), "TaskbarQuotaBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var msg = L.T($"發現新版本 v{info.LatestVersion}（目前 v{info.CurrentVersion}）。\n\n要立即下載並更新重開嗎？（原本的設定與寵物資料都會保留）",
            $"Version {info.LatestVersion} is available (you have {info.CurrentVersion}).\n\nDownload, update and restart now? (Your settings and pets are kept.)");
        if (!string.IsNullOrWhiteSpace(info.ReleaseNotes))
        {
            var notes = info.ReleaseNotes!.Trim();
            if (notes.Length > 260) notes = notes.Substring(0, 260) + "...";
            msg += L.T($"\n\n更新內容：\n{notes}", $"\n\nWhat's new:\n{notes}");
        }

        var ans = MessageBox.Show(msg, L.T("TaskbarQuotaBar 更新", "Update TaskbarQuotaBar"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (ans != DialogResult.Yes) return;

        if (_updateMenuItem is not null)
            _updateMenuItem.Text = L.T("正在下載更新...", "Downloading update...");

        var (ok, err) = await AppUpdater.DownloadAndLaunchRelayAsync(info);
        if (!ok)
        {
            if (_updateMenuItem is not null)
                _updateMenuItem.Text = NewVersionLabel(info.LatestVersion);
            MessageBox.Show(L.T($"更新失敗：{err}", $"Update failed: {err}"), "TaskbarQuotaBar", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _petBar.SavePetsState();
        _petBar.Close();
        _trayIcon.Visible = false;
        Application.Exit();
    }

    private string CheckUpdateLabel => L.T($"檢查更新 (v{AppUpdater.CurrentVersion})", $"Check for updates (v{AppUpdater.CurrentVersion})");

    private static string NewVersionLabel(string? v) => L.T($"有新版 v{v} 可更新！", $"Update to v{v} available!");

    internal static string ScreenLabel(ScreenSlot[] screens, int i) => screens[i].Primary
        ? L.T($"螢幕 {i + 1}（主螢幕）", $"Screen {i + 1} (main)")
        : L.T($"螢幕 {i + 1}（副螢幕）", $"Screen {i + 1}");

    // The screen the strip is actually on (the chosen one, or the main screen when the chosen one has no taskbar)
    private int GetTargetScreenIndex()
    {
        var screens = TaskbarLocator.AllScreens();
        var on = (_tb ?? TaskbarLocator.Find(_settings.ScreenIndex)).Screen.DeviceName;
        int idx = Array.FindIndex(screens, s => s.DeviceName == on);
        return idx >= 0 ? idx : 0;
    }

    // Which AIs get a slot: the ones this computer has; both when it has neither
    private List<(ProviderQuota Q, bool IsClaude)> VisibleProviders()
    {
        bool claude = ClaudePaths.LooksInstalled || _claude.Ok;
        bool ag = QuotaFetcher.AntigravityLooksInstalled || _antigravity.Ok;
        if (!claude && !ag) claude = ag = true;
        var list = new List<(ProviderQuota, bool)>();
        if (claude) list.Add((_claude, true));
        if (ag) list.Add((_antigravity, false));
        return list;
    }

    // Size at 100% scale; side taskbars get a narrow stacked version, crowded taskbars a version without bars
    private Size LogicalSize(TaskbarInfo tb)
    {
        int n = VisibleProviders().Count;
        if (!tb.Horizontal) return new Size(CompactWidth, n * CompactBlockHeight + (n - 1) * CompactGap);
        if (_narrow) return new Size(n * NarrowColW + (n - 1) * NarrowGap, 40);
        bool expanded = _badge;
        if (_settings.VerticalPerProvider)
        {
            int colW = expanded ? 142 : 116;
            return new Size(n == 1 ? colW + 4 : (expanded ? 294 : 242), 40);
        }
        return new Size(expanded ? 276 : 224, 40);
    }

    private const int CompactWidth = 56;
    private const int CompactBlockHeight = 46;
    private const int CompactGap = 6;
    private const int NarrowColW = 54;
    private const int NarrowGap = 8;

    // Which form the strip takes right now: chosen in AttachAndPosition so it never covers icons or the clock
    private bool _narrow;
    private bool _badge;
    private bool _wantBadge;
    private int _autoQuota = -1;

    private Size PhysicalSize(TaskbarInfo tb)
    {
        var s = LogicalSize(tb);
        return new Size((int)Math.Ceiling(s.Width * tb.Scale), (int)Math.Ceiling(s.Height * tb.Scale));
    }

    // render: redraw afterwards, since the chosen form (full, without countdown, without bars) may have changed
    private void AttachAndPosition() => AttachAndPosition(render: true);

    private void AttachAndPosition(bool render)
    {
        if (!IsHandleCreated || IsDisposed) return;
        var tb = TaskbarLocator.Find(_settings.ScreenIndex);
        _tb = tb;

        if (tb.Hwnd != IntPtr.Zero && _attachedTaskbar != tb.Hwnd)
        {
            SetWindowLongPtr(Handle, GWLP_HWNDPARENT, tb.Hwnd);
            _attachedTaskbar = tb.Hwnd;
        }

        int offset = tb.Horizontal ? _settings.OffsetX : _settings.OffsetY;
        var petPx = _petBar.AutoPlacedSizeOn(tb);
        int roomForPets = petPx.Width > 0 ? petPx.Width + (int)(10 * tb.Scale) : 0;

        // Full strip first; if that would cover icons or the clock here, drop the reset countdown, then the bars
        _wantBadge = NeedsResetBadge();
        Size size = default;
        Point pos = default;
        bool placed = false;
        // The spot the user dragged to first; if no form fits anywhere near it (e.g. scaling changed), the automatic spot
        foreach (int spot in offset < 0 ? new[] { -1 } : new[] { offset, -1 })
        {
            foreach (var (narrow, badge) in new[] { (false, _wantBadge), (false, false), (true, false) }.Distinct())
            {
                _narrow = narrow;
                _badge = badge;
                size = PhysicalSize(tb);
                int auto = TaskbarLocator.AutoQuotaOffset(tb, size, roomForPets, _autoQuota);
                pos = TaskbarLocator.Place(tb, size, spot, auto);
                // A spot the user dragged to may sit a little over an icon: slide it into the nearest free stretch
                if (TaskbarLocator.NudgeIntoFree(tb, pos, size) is Point free) { pos = free; placed = true; break; }
            }
            if (placed) break;
        }
        // Not even the narrow strip fits anywhere free: cover the weather button rather than Start or the icons
        if (!placed && TaskbarLocator.LeastCovering(tb, pos, size) is Point over) pos = over;
        _autoQuota = offset < 0 ? TaskbarLocator.OffsetFrom(tb, pos, size) : -1;
        // While hidden (fullscreen app, taskbar tucked away) only move it; it is shown again when that ends
        SetWindowPos(Handle, HWND_TOPMOST, pos.X, pos.Y, size.Width, size.Height,
            SWP_NOACTIVATE | SWP_NOOWNERZORDER | (_hidden ? 0u : SWP_SHOWWINDOW));
        WriteDiag($"quota screen={tb.Screen.DeviceName} tb={tb.Rect} edge={tb.Edge} scale={tb.Scale:0.##} gaps={string.Join(";", TaskbarLocator.FreeGaps(tb) ?? new List<(int, int)>())} narrow={_narrow} badge={_badge} pos=({pos.X},{pos.Y}) size={size.Width}x{size.Height}");

        // The pet strip's automatic spot depends on where this strip is
        if (_petBar.IsHandleCreated) _petBar.PositionOnTaskbar();
        if (render) RenderLayered();
    }

    private void EnsureAttached()
    {
        if (!IsHandleCreated || IsDisposed || _dragging) return;
        var tb = TaskbarLocator.Find(_settings.ScreenIndex);
        bool hide = tb.HiddenNow
            || FullscreenDetector.IsScreenFullscreen(tb.Screen.Bounds, tb.Hwnd, Handle, _petBar.IsHandleCreated ? _petBar.Handle : IntPtr.Zero);
        if (hide)
        {
            if (!_hidden)
            {
                _hidden = true;
                _toolTip.Hide(this);
                ShowWindow(Handle, SW_HIDE);
            }
            return;
        }
        if (_hidden)
        {
            _hidden = false;
            ShowWindow(Handle, SW_SHOWNOACTIVATE);
            AttachAndPosition();
            RenderLayered();
            return;
        }
        if (!tb.SameLayout(_tb))
        {
            // Taskbar moved, resized, changed scale or came back after being hidden
            AttachAndPosition();
            RenderLayered();
            return;
        }
        // Keeps Windows' view of the icons fresh (read in the background every few seconds); a change re-picks spots
        TaskbarLocator.FreeGaps(tb);
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    private void OnBarMouseDown(object? sender, MouseEventArgs e)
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

    private void OnBarMouseMove(object? sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var cur = Cursor.Position;
        int dx = cur.X - _dragStartMouse.X;
        int dy = cur.Y - _dragStartMouse.Y;
        if (!_dragMoved && Math.Abs(dx) + Math.Abs(dy) < 4) return;
        _dragMoved = true;

        _toolTip.Hide(this);
        int newX = _dragStartFormLoc.X + dx;
        int newY = _dragStartFormLoc.Y + dy;
        SetWindowPos(Handle, HWND_TOPMOST, newX, newY, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    private void OnBarMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right)
        {
            SetForegroundWindow(_menuHost.Handle);
            _menu.Show(Cursor.Position);
            return;
        }
        if (!_dragging) return;
        _dragging = false;
        if (!_dragMoved)
        {
            // A plain click while Claude shows "--" for lack of a sign-in: sign this account in
            WriteDiag($"click needsLogin={_claude.NeedsLogin} ok={_claude.Ok}");
            if (_claude.NeedsLogin) _ = SignInClaudeAsync();
            return;
        }

        GetWindowRect(Handle, out var curRect);
        var center = new Point(curRect.Left + Width / 2, curRect.Top + Height / 2);
        var screens = TaskbarLocator.AllScreens();
        int idx = Array.FindIndex(screens, s => s.Bounds.Contains(center));
        if (idx >= 0) _settings.ScreenIndex = idx;

        var tb = TaskbarLocator.Find(_settings.ScreenIndex);
        var size = PhysicalSize(tb);
        int offset = TaskbarLocator.OffsetFrom(tb, new Point(curRect.Left, curRect.Top), size);
        if (tb.Horizontal) _settings.OffsetX = offset; else _settings.OffsetY = offset;
        _settings.Save();
        AttachAndPosition();
    }

    // One file of last numbers per account, so another account's numbers are never shown
    private static string ClaudeCachePath(string accountId) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarQuotaBar",
            "claude-cache-" + new string(accountId.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray()) + ".json");

    private static ProviderQuota? LoadClaudeCache(ClaudeAccount? current)
    {
        try
        {
            // Unknown account: better to show nothing than numbers that may belong to someone else
            if (current is null) return null;
            var path = ClaudeCachePath(current.Uuid);
            if (!File.Exists(path)) return null;
            var obj = JsonEx.ParseObject(File.ReadAllText(path));
            if (obj is null) return null;
            var ok = obj.TryGetValue("Ok", out var okVal) && okVal is bool b && b;
            if (!ok) return null;
            var accountId = JsonEx.GetString(obj, "AccountId");
            if (accountId != current.Uuid) return null;

            return new ProviderQuota
            {
                Ok = true,
                AccountId = accountId,
                Email = JsonEx.GetString(obj, "Email"),
                FiveHourPercent = JsonEx.GetDouble(obj, "FiveHourPercent"),
                FiveHourReset = JsonEx.GetDate(obj, "FiveHourReset"),
                SevenDayPercent = JsonEx.GetDouble(obj, "SevenDayPercent"),
                SevenDayReset = JsonEx.GetDate(obj, "SevenDayReset"),
                FetchedAt = JsonEx.GetDate(obj, "FetchedAt") ?? DateTimeOffset.Now,
                IsCachedFallback = true
            };
        }
        catch { }
        return null;
    }

    private static void SaveClaudeCache(ProviderQuota q)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(q.AccountId)) return;
            var path = ClaudeCachePath(q.AccountId!);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var obj = new Dictionary<string, object?>
            {
                ["Ok"] = q.Ok,
                ["AccountId"] = q.AccountId,
                ["Email"] = q.Email,
                ["FiveHourPercent"] = q.FiveHourPercent,
                ["FiveHourReset"] = q.FiveHourReset?.ToString("O"),
                ["SevenDayPercent"] = q.SevenDayPercent,
                ["SevenDayReset"] = q.SevenDayReset?.ToString("O"),
                ["FetchedAt"] = q.FetchedAt.ToString("O")
            };
            File.WriteAllText(path, JsonEx.Serialize(obj));
        }
        catch { }
    }

    private async Task RefreshQuotasAsync(bool forceClaude = false)
    {
        if (_isFetching) return;
        _isFetching = true;
        int timeoutsBefore = HttpGuard.Timeouts;
        try
        {
            var now = DateTimeOffset.Now;
            ClaudeAuth.RememberFileLogin();
            // Switching accounts in Claude takes effect on the next minute tick, no refresh click needed
            var current = ClaudeAuth.ReadCurrentAccount();
            bool accountChanged = current is not null && current.Uuid != _claude.AccountId;
            bool shouldPollClaude = forceClaude || accountChanged || now >= _nextClaudePoll;

            Task<ProviderQuota>? claudeTask = shouldPollClaude ? FetchWithinLimitAsync("Claude", _fetcher.FetchClaudeAsync) : null;
            var agTask = FetchWithinLimitAsync("Antigravity", _fetcher.FetchAntigravityAsync);

            if (claudeTask is not null)
            {
                await Task.WhenAll(claudeTask, agTask);
                var freshClaude = await claudeTask;
                if (freshClaude.Ok)
                {
                    freshClaude.IsCachedFallback = false;
                    _claude = freshClaude;
                    SaveClaudeCache(freshClaude);
                    _claudeBackoffMinutes = 5;
                    _nextClaudePoll = DateTimeOffset.Now.AddMinutes(5);
                }
                else
                {
                    WriteDiag($"claude fetch failed: {freshClaude.Error}");
                    // No answer at all is worth trying again on the next minute tick
                    bool timedOut = HttpGuard.Timeouts != timeoutsBefore;
                    int waitSec = freshClaude.NeedsLogin ? 60 : timedOut && !freshClaude.IsRateLimited ? 30 : freshClaude.RetryAfterSeconds
                        ?? (freshClaude.IsRateLimited ? _claudeBackoffMinutes * 60 : 180);
                    if (freshClaude.IsRateLimited)
                    {
                        _claudeBackoffMinutes = Math.Min(15, _claudeBackoffMinutes + 5);
                    }
                    _nextClaudePoll = DateTimeOffset.Now.AddSeconds(waitSec);

                    // Old numbers may only stand in for the same account, and never when that account needs a login
                    if (_claude.Ok && !freshClaude.NeedsLogin && _claude.AccountId == freshClaude.AccountId)
                    {
                        _claude.IsCachedFallback = true;
                        _claude.IsRateLimited = freshClaude.IsRateLimited;
                        _claude.Error = freshClaude.Error;
                    }
                    else
                    {
                        _claude = freshClaude;
                    }
                }
            }
            else
            {
                await agTask;
            }

            var freshAg = await agTask;
            if (freshAg.Ok || !_antigravity.Ok)
            {
                _antigravity = freshAg;
            }
            else
            {
                // Antigravity closed: keep the last numbers but mark them as old
                _antigravity.IsCachedFallback = true;
                _antigravity.Error = freshAg.Error;
            }

            ClearPassedWindows(_claude);
            ClearPassedWindows(_antigravity);
            UpdateTooltip();
            RenderLayered();
        }
        catch (Exception ex)
        {
            WriteDiag($"refresh failed: {ex}");
        }
        finally
        {
            if (HttpGuard.Timeouts != timeoutsBefore)
            {
                // The abandoned request may still hold its connection: start the next fetch on fresh ones
                WriteDiag("a request never finished, using new connections");
                _fetcher = new QuotaFetcher();
            }
            _isFetching = false;
        }
    }

    // Runs off the UI thread and always comes back, so one stuck fetch can never stop the ones after it
    private static async Task<ProviderQuota> FetchWithinLimitAsync(string name, Func<Task<ProviderQuota>> fetch)
    {
        try
        {
            return await HttpGuard.Within(Task.Run(fetch), s_fetchLimit, name);
        }
        catch (Exception ex)
        {
            return new ProviderQuota { Ok = false, AccountId = name == "Claude" ? ClaudeAuth.ReadCurrentAccount()?.Uuid : null, Error = ex.Message };
        }
    }

    // When showing old numbers, a window whose reset time has passed is back to 0%
    private static void ClearPassedWindows(ProviderQuota q)
    {
        var now = DateTimeOffset.Now;
        if (q.FiveHourReset is DateTimeOffset fh && fh <= now)
        {
            q.FiveHourPercent = 0;
            q.FiveHourReset = null;
        }
        if (q.SevenDayReset is DateTimeOffset sd && sd <= now)
        {
            q.SevenDayPercent = 0;
            q.SevenDayReset = null;
        }
    }

    private void UpdateTooltip()
    {
        _toolTip.SetToolTip(this, BuildQuotaTooltip());
    }

    private string BuildQuotaTooltip()
    {
        var sb = new StringBuilder();
        sb.AppendLine(_settings.ShowRemaining ? L.T("顯示：剩餘 %", "Showing: remaining %") : L.T("顯示：已用 %", "Showing: used %"));
        int claudeRetryMins = Math.Max(1, (int)Math.Ceiling((_nextClaudePoll - DateTimeOffset.Now).TotalMinutes));

        foreach (var (q, isClaude) in VisibleProviders())
        {
            sb.AppendLine();
            var name = isClaude ? "Claude Code" : "Antigravity";
            var title = L.T($"【{name}】", $"[{name}] ");
            sb.AppendLine(string.IsNullOrWhiteSpace(q.Email) ? title.TrimEnd() : title + q.Email);

            if (q.Ok)
            {
                var prefix = isClaude ? "" : "Gemini ";
                sb.AppendLine($"  {prefix}5h: {FormatDisplayPct(q.FiveHourPercent)}  {FormatReset(q.FiveHourReset)}");
                sb.AppendLine($"  {prefix}7d: {FormatDisplayPct(q.SevenDayPercent)}  {FormatReset(q.SevenDayReset)}");
                if (!isClaude && (q.ExtraFiveHourPercent.HasValue || q.ExtraSevenDayPercent.HasValue))
                    sb.AppendLine($"  Claude/GPT: 5h {FormatDisplayPct(q.ExtraFiveHourPercent)} / 7d {FormatDisplayPct(q.ExtraSevenDayPercent)}");
                if (q.IsCachedFallback)
                {
                    var why = q.Error ?? L.T("暫時抓不到", "temporarily unavailable");
                    if (isClaude) why += L.T($"，約 {claudeRetryMins} 分後重試", $", retrying in about {claudeRetryMins} min");
                    sb.AppendLine(L.T($"  （沿用 {q.FetchedAt:HH:mm} 的紀錄：{why}）", $"  (Numbers from {q.FetchedAt:HH:mm}: {why})"));
                }
            }
            else
            {
                var err = q.Error ?? L.T("未知錯誤", "unknown error");
                if (isClaude && !q.NeedsLogin) err += L.T($"（約 {claudeRetryMins} 分後重試）", $" (retrying in about {claudeRetryMins} min)");
                sb.AppendLine(q.NeedsLogin ? $"  {err}" : L.T($"  抓不到：{err}", $"  Not available: {err}"));
            }
        }

        sb.Append(L.T($"\n最後更新：{DateTime.Now:HH:mm:ss}（按住拖動、右鍵開選單）", $"\nUpdated {DateTime.Now:HH:mm:ss} (drag to move, right-click for menu)"));
        return sb.ToString();
    }

    private static bool IsLightTaskbar()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("SystemUsesLightTheme");
            if (val is int i) return i == 1;
        }
        catch { }
        return false;
    }

    private bool NeedsResetBadge()
    {
        return VisibleProviders().Any(p =>
            ShouldShowShortReset(p.Q.FiveHourPercent, p.Q.FiveHourReset)
            || ShouldShowShortReset(p.Q.SevenDayPercent, p.Q.SevenDayReset));
    }

    private static bool ShouldShowShortReset(double? usedPct, DateTimeOffset? reset)
        => usedPct.HasValue && usedPct.Value >= 80.0 && reset.HasValue;

    private static string FormatShortReset(DateTimeOffset? reset)
    {
        if (reset is null) return "";
        var diff = reset.Value - DateTimeOffset.Now;
        if (diff.TotalSeconds <= 0) return "0m";
        if (diff.TotalDays >= 1) return $"{(int)Math.Ceiling(diff.TotalDays)}d";
        if (diff.TotalHours >= 1) return $"{(int)Math.Ceiling(diff.TotalHours)}h";
        return $"{Math.Max(1, (int)Math.Ceiling(diff.TotalMinutes))}m";
    }

    private void RenderLayered()
    {
        if (!IsHandleCreated || IsDisposed) return;

        var tb = _tb ?? TaskbarLocator.Find(_settings.ScreenIndex);
        var size = PhysicalSize(tb);
        if (Size != size || NeedsResetBadge() != _wantBadge)
        {
            AttachAndPosition(render: false);
            tb = _tb ?? tb;
            size = PhysicalSize(tb);
        }
        var logical = LogicalSize(tb);
        bool isLight = IsLightTaskbar();
        bool expanded = _badge;
        var providers = VisibleProviders();

        using var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        // Text sizes are meant at 100%; the scale transform below is the only enlargement. Without this the
        // bitmap takes the system scale at app start, and text grows twice (and stays wrong after scaling changes)
        bmp.SetResolution(96, 96);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // Alpha = 1/255: visually 100% transparent over taskbar, while still clickable/draggable
            g.Clear(Color.FromArgb(1, 0, 0, 0));

            // Everything below is laid out at 100% and scaled to the taskbar's display scale
            g.ScaleTransform(tb.Scale, tb.Scale);

            using var labelFont = new Font("Segoe UI", 8f, FontStyle.Regular);
            using var numFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            using var resetFont = new Font("Segoe UI", 7.5f, FontStyle.Regular);

            if (!tb.Horizontal)
            {
                int y = 0;
                foreach (var (q, isClaude) in providers)
                {
                    DrawCompactBlock(g, y, q, isClaude, labelFont, numFont, isLight);
                    y += CompactBlockHeight + CompactGap;
                }
            }
            else if (_narrow)
            {
                for (int i = 0; i < providers.Count; i++)
                {
                    var (q, isClaude) = providers[i];
                    DrawNarrowColumn(g, i * (NarrowColW + NarrowGap), q, isClaude, numFont, isLight);
                }
            }
            else if (_settings.VerticalPerProvider)
            {
                int colW = expanded ? 142 : 116;
                for (int i = 0; i < providers.Count; i++)
                {
                    var (q, isClaude) = providers[i];
                    DrawProviderColumn(g, i == 0 ? 0 : colW + 10, q, isClaude, labelFont, numFont, resetFont, expanded, isLight);
                    if (i == 0 && providers.Count > 1)
                    {
                        var divColor = isLight ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(55, 255, 255, 255);
                        using var divPen = new Pen(divColor, 1f);
                        g.DrawLine(divPen, colW + 4, 6, colW + 4, logical.Height - 6);
                    }
                }
            }
            else
            {
                int[] tops = providers.Count == 1 ? new[] { 11 } : new[] { 2, 20 };
                for (int i = 0; i < providers.Count; i++)
                {
                    var (q, isClaude) = providers[i];
                    if (isClaude) DrawClaudeIcon(g, 13f, tops[i] + 9f, 5.2f);
                    else DrawAntigravityIcon(g, 13f, tops[i] + 9f, 5.2f);
                    DrawRow(g, 0, tops[i], 18, q, labelFont, numFont, resetFont, expanded, isLight);
                }
            }
        }

        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr oldBitmap = SelectObject(memDc, hBitmap);
        try
        {
            var sz = new SIZE { CX = size.Width, CY = size.Height };
            var srcPt = new POINT { X = 0, Y = 0 };
            var blend = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AC_SRC_ALPHA
            };
            UpdateLayeredWindow(Handle, screenDc, IntPtr.Zero, ref sz, memDc, ref srcPt, 0, ref blend, ULW_ALPHA);
        }
        finally
        {
            SelectObject(memDc, oldBitmap);
            DeleteObject(hBitmap);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static StringFormat NewFormat(StringAlignment align) => new()
    {
        Alignment = align,
        LineAlignment = StringAlignment.Center,
        // Never cut characters off: a clipped "100%" reads as "10"
        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
        Trimming = StringTrimming.None
    };

    private static Color ErrorColor(bool isLight) => isLight ? Color.FromArgb(245, 200, 45, 45) : Color.FromArgb(245, 235, 115, 115);

    // --test-render <folder>: draws every layout on dark and light taskbars, so layouts this PC can't show can still be checked
    internal static int RenderTest(string dir)
    {
        Directory.CreateDirectory(dir);
        var f = (QuotaBarForm)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(QuotaBarForm));
        typeof(QuotaBarForm).GetField(nameof(_settings), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(f, new AppSettings());

        var ok = new ProviderQuota { Ok = true, FiveHourPercent = 32, SevenDayPercent = 76, FiveHourReset = DateTimeOffset.Now.AddHours(2), SevenDayReset = DateTimeOffset.Now.AddDays(3) };
        var states = new (string Name, ProviderQuota Claude)[]
        {
            ("signin", new ProviderQuota { Ok = false, NeedsLogin = true }),
            ("error", new ProviderQuota { Ok = false, Error = "HTTP 500" }),
            ("ok", ok)
        };
        var ag = new ProviderQuota { Ok = true, FiveHourPercent = 1, SevenDayPercent = 99 };

        foreach (var (name, claude) in states)
        foreach (var isLight in new[] { false, true })
        {
            var bg = isLight ? Color.FromArgb(238, 238, 238) : Color.FromArgb(28, 28, 28);
            void Save(string layout, int w, int h, Action<Graphics, Font, Font, Font> draw)
            {
                const int zoom = 3;
                using var bmp = new Bitmap(w * zoom, h * zoom);
                using var g = Graphics.FromImage(bmp);
                g.Clear(bg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(zoom, zoom);
                using var labelFont = new Font("Segoe UI", 8f, FontStyle.Regular);
                using var numFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                using var resetFont = new Font("Segoe UI", 7.5f, FontStyle.Regular);
                draw(g, labelFont, numFont, resetFont);
                bmp.Save(Path.Combine(dir, $"{layout}-{name}-{(isLight ? "light" : "dark")}.png"), ImageFormat.Png);
            }

            Save("columns", 242, 40, (g, lf, nf, rf) =>
            {
                f.DrawProviderColumn(g, 0, claude, true, lf, nf, rf, false, isLight);
                using var divPen = new Pen(isLight ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(55, 255, 255, 255), 1f);
                g.DrawLine(divPen, 120, 6, 120, 34);
                f.DrawProviderColumn(g, 126, ag, false, lf, nf, rf, false, isLight);
            });
            Save("rows", 224, 40, (g, lf, nf, rf) =>
            {
                DrawClaudeIcon(g, 13f, 11f, 5.2f);
                f.DrawRow(g, 0, 2, 18, claude, lf, nf, rf, false, isLight);
                DrawAntigravityIcon(g, 13f, 29f, 5.2f);
                f.DrawRow(g, 0, 20, 18, ag, lf, nf, rf, false, isLight);
            });
            Save("narrow", 2 * NarrowColW + NarrowGap, 40, (g, lf, nf, rf) =>
            {
                f.DrawNarrowColumn(g, 0, claude, true, nf, isLight);
                f.DrawNarrowColumn(g, NarrowColW + NarrowGap, ag, false, nf, isLight);
            });
            Save("vertical", CompactWidth, 2 * CompactBlockHeight + CompactGap, (g, lf, nf, rf) =>
            {
                f.DrawCompactBlock(g, 0, claude, true, lf, nf, isLight);
                f.DrawCompactBlock(g, CompactBlockHeight + CompactGap, ag, false, lf, nf, isLight);
            });
        }
        Console.WriteLine($"RENDER: wrote {Directory.GetFiles(dir, "*.png").Length} images to {dir}");
        return 0;
    }

    // Claude orange, darkened on light taskbars so the text keeps 4.5:1 contrast
    private static Color SignInColor(bool isLight) => isLight ? Color.FromArgb(160, 70, 24) : Color.FromArgb(240, 150, 110);

    // Shown in place of the two "--" rows when this account has to sign in: a click on the bar opens the sign-in page
    private static void DrawSignInPrompt(Graphics g, RectangleF area, Font font, bool isLight, StringAlignment align)
    {
        using var brush = new SolidBrush(SignInColor(isLight));
        using var fmt = NewFormat(align);
        // Segoe UI has no Chinese glyphs, so Chinese gets a CJK UI font in bold to match the bold numbers beside it
        using var zhFont = L.Zh ? new Font("Microsoft JhengHei UI", font.Size, FontStyle.Bold) : null;
        g.DrawString(L.T("登入", "Sign in"), zhFont ?? font, brush, area, fmt);
    }

    private void DrawProviderColumn(Graphics g, int baseX, ProviderQuota q, bool isClaude,
        Font labelFont, Font numFont, Font resetFont, bool expanded, bool isLight)
    {
        if (isClaude)
            DrawClaudeIcon(g, baseX + 11f, 20f, 6.2f);
        else
            DrawAntigravityIcon(g, baseX + 11f, 20f, 6.2f);

        using var leftFmt = NewFormat(StringAlignment.Near);
        using var rightFmt = NewFormat(StringAlignment.Far);

        int metricX = baseX + 22;
        if (q.NeedsLogin)
        {
            DrawSignInPrompt(g, new RectangleF(metricX, 2, 88, 36), numFont, isLight, StringAlignment.Near);
            return;
        }
        if (!q.Ok)
        {
            using var errBrush = new SolidBrush(ErrorColor(isLight));
            g.DrawString("5h  --", labelFont, errBrush, new RectangleF(metricX, 2, 88, 18), leftFmt);
            g.DrawString("7d  --", labelFont, errBrush, new RectangleF(metricX, 20, 88, 18), leftFmt);
            return;
        }

        DrawMetric(g, metricX, 2, 18, "5h", q.FiveHourPercent, q.FiveHourReset, q.IsCachedFallback, labelFont, numFont, resetFont, leftFmt, rightFmt, expanded, isLight);
        DrawMetric(g, metricX, 20, 18, "7d", q.SevenDayPercent, q.SevenDayReset, q.IsCachedFallback, labelFont, numFont, resetFont, leftFmt, rightFmt, expanded, isLight);
    }

    private void DrawRow(Graphics g, int baseX, int top, int rowHeight, ProviderQuota q,
        Font labelFont, Font numFont, Font resetFont, bool expanded, bool isLight)
    {
        using var leftFmt = NewFormat(StringAlignment.Near);
        using var rightFmt = NewFormat(StringAlignment.Far);

        int secondX = baseX + (expanded ? 150 : 124);

        if (q.NeedsLogin)
        {
            DrawSignInPrompt(g, new RectangleF(baseX + 24, top, 88, rowHeight), numFont, isLight, StringAlignment.Near);
            return;
        }
        if (!q.Ok)
        {
            using var errBrush = new SolidBrush(ErrorColor(isLight));
            g.DrawString("5h  --", labelFont, errBrush, new RectangleF(baseX + 24, top, 88, rowHeight), leftFmt);
            g.DrawString("7d  --", labelFont, errBrush, new RectangleF(secondX, top, 88, rowHeight), leftFmt);
            return;
        }

        DrawMetric(g, baseX + 24, top, rowHeight, "5h", q.FiveHourPercent, q.FiveHourReset, q.IsCachedFallback, labelFont, numFont, resetFont, leftFmt, rightFmt, expanded, isLight);
        DrawMetric(g, secondX, top, rowHeight, "7d", q.SevenDayPercent, q.SevenDayReset, q.IsCachedFallback, labelFont, numFont, resetFont, leftFmt, rightFmt, expanded, isLight);
    }

    // Version without bars for crowded taskbars: icon, then the 5h number on top and the 7d number below
    // (same order as the full strip; the hover text names them)
    private void DrawNarrowColumn(Graphics g, int x, ProviderQuota q, bool isClaude, Font numFont, bool isLight)
    {
        if (isClaude) DrawClaudeIcon(g, x + 7f, 20f, 5.2f);
        else DrawAntigravityIcon(g, x + 7f, 20f, 5.2f);

        if (q.NeedsLogin)
        {
            DrawSignInPrompt(g, new RectangleF(x + 14, 2, NarrowColW - 14, 36), numFont, isLight, StringAlignment.Near);
            return;
        }

        // Starts right after the icon, so a short "--" stays next to its own icon
        using var rightFmt = NewFormat(StringAlignment.Near);
        var rows = new[] { q.FiveHourPercent, q.SevenDayPercent };
        for (int i = 0; i < rows.Length; i++)
        {
            int top = 2 + i * 18;
            var pct = rows[i];
            var color = !q.Ok ? ErrorColor(isLight) : q.IsCachedFallback ? GetTextColor(null, isLight) : GetTextColor(pct, isLight);
            using var numBrush = new SolidBrush(color);
            g.DrawString(q.Ok ? FormatDisplayPct(pct) : "--", numFont, numBrush, new RectangleF(x + 14, top, NarrowColW - 14, 18), rightFmt);
        }
    }

    // Narrow stacked version for taskbars on the left or right edge: icon, then 5h and 7d lines
    private void DrawCompactBlock(Graphics g, int y, ProviderQuota q, bool isClaude, Font labelFont, Font numFont, bool isLight)
    {
        if (isClaude) DrawClaudeIcon(g, CompactWidth / 2f, y + 7f, 5.2f);
        else DrawAntigravityIcon(g, CompactWidth / 2f, y + 7f, 5.2f);

        if (q.NeedsLogin)
        {
            DrawSignInPrompt(g, new RectangleF(0, y + 14, CompactWidth, 32), numFont, isLight, StringAlignment.Center);
            return;
        }

        using var leftFmt = NewFormat(StringAlignment.Near);
        using var rightFmt = NewFormat(StringAlignment.Far);
        var labelColor = isLight ? Color.FromArgb(215, 75, 75, 75) : Color.FromArgb(200, 210, 210, 210);
        using var labelBrush = new SolidBrush(labelColor);

        var rows = new[] { ("5h", q.FiveHourPercent), ("7d", q.SevenDayPercent) };
        for (int i = 0; i < rows.Length; i++)
        {
            var top = y + 14 + i * 16;
            var (label, pct) = rows[i];
            g.DrawString(label, labelFont, labelBrush, new RectangleF(3, top, 20, 16), leftFmt);
            var color = !q.Ok ? ErrorColor(isLight) : q.IsCachedFallback ? GetTextColor(null, isLight) : GetTextColor(pct, isLight);
            using var numBrush = new SolidBrush(color);
            g.DrawString(q.Ok ? FormatDisplayPct(pct) : "--", numFont, numBrush, new RectangleF(16, top, CompactWidth - 18, 16), rightFmt);
        }
    }

    private void DrawMetric(Graphics g, int x, int top, int rowHeight, string label, double? usedPct, DateTimeOffset? resetAt, bool stale,
        Font labelFont, Font numFont, Font resetFont, StringFormat leftFmt, StringFormat rightFmt, bool expanded, bool isLight)
    {
        var labelColor = isLight ? Color.FromArgb(215, 75, 75, 75) : Color.FromArgb(200, 210, 210, 210);
        using (var labelBrush = new SolidBrush(labelColor))
        {
            g.DrawString(label, labelFont, labelBrush, new RectangleF(x, top, 22, rowHeight), leftFmt);
        }

        int barX = x + 19;
        int barW = expanded ? 34 : 38;
        int barH = 5;
        int barY = top + (rowHeight - barH) / 2;

        var trackColor = isLight ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(80, 255, 255, 255);
        using (var trackBrush = new SolidBrush(trackColor))
        using (var trackPath = CreateRoundedRect(new RectangleF(barX, barY, barW, barH), 2.5f))
        {
            g.FillPath(trackBrush, trackPath);
        }

        if (usedPct.HasValue)
        {
            double displayVal = _settings.ShowRemaining ? MathEx.Clamp(100.0 - usedPct.Value, 0, 100) : MathEx.Clamp(usedPct.Value, 0, 100);
            float fillW = (float)(barW * (displayVal / 100.0));
            if (fillW > 0.8f)
            {
                fillW = Math.Max(fillW, 3f);
                // Old numbers kept from an earlier fetch are drawn faded
                var barColor = GetBarColor(usedPct.Value);
                if (stale) barColor = Color.FromArgb(110, barColor);
                using var fillBrush = new SolidBrush(barColor);
                using var fillPath = CreateRoundedRect(new RectangleF(barX, barY, Math.Min(fillW, barW), barH), 2.5f);
                g.FillPath(fillBrush, fillPath);
            }
        }

        int numX = barX + barW + 2;
        using var textBrush = new SolidBrush(stale ? GetTextColor(null, isLight) : GetTextColor(usedPct, isLight));
        var text = FormatDisplayPct(usedPct);
        g.DrawString(text, numFont, textBrush, new RectangleF(numX, top, 36, rowHeight), rightFmt);

        if (expanded && ShouldShowShortReset(usedPct, resetAt))
        {
            var resetColor = isLight ? Color.FromArgb(205, 95, 95, 95) : Color.FromArgb(190, 215, 215, 215);
            using var resetBrush = new SolidBrush(resetColor);
            g.DrawString(FormatShortReset(resetAt), resetFont, resetBrush, new RectangleF(numX + 37, top, 30, rowHeight), leftFmt);
        }
    }

    private static void DrawClaudeIcon(Graphics g, float cx, float cy, float r)
    {
        using var pen = new Pen(Color.FromArgb(232, 131, 88), 1.45f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        for (int i = 0; i < 8; i++)
        {
            double angle = i * Math.PI / 4.0;
            float x1 = cx + (float)(Math.Cos(angle) * (r * 0.25f));
            float y1 = cy + (float)(Math.Sin(angle) * (r * 0.25f));
            float x2 = cx + (float)(Math.Cos(angle) * r);
            float y2 = cy + (float)(Math.Sin(angle) * r);
            g.DrawLine(pen, x1, y1, x2, y2);
        }
    }

    private static void DrawAntigravityIcon(Graphics g, float cx, float cy, float r)
    {
        using var brush = new LinearGradientBrush(
            new PointF(cx - r, cy - r),
            new PointF(cx + r, cy + r),
            Color.FromArgb(88, 166, 255),
            Color.FromArgb(165, 118, 255));
        using var pen = new Pen(brush, 1.75f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        var pts = new[]
        {
            new PointF(cx - r * 0.78f, cy + r * 0.85f),
            new PointF(cx, cy - r * 0.92f),
            new PointF(cx + r * 0.78f, cy + r * 0.85f)
        };
        g.DrawLines(pen, pts);
        g.DrawLine(pen, cx - r * 0.42f, cy + r * 0.25f, cx + r * 0.42f, cy + r * 0.25f);
    }

    private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        float d = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Color GetBarColor(double usedPct)
    {
        if (usedPct >= 90) return Color.FromArgb(242, 99, 99);
        if (usedPct >= 70) return Color.FromArgb(245, 166, 35);
        return Color.FromArgb(76, 195, 138);
    }

    private static Color GetTextColor(double? usedPct, bool isLight)
    {
        if (usedPct is null) return isLight ? Color.FromArgb(120, 120, 120) : Color.FromArgb(150, 150, 150);
        if (usedPct >= 90) return isLight ? Color.FromArgb(208, 42, 42) : Color.FromArgb(255, 115, 115);
        if (usedPct >= 70) return isLight ? Color.FromArgb(196, 112, 0) : Color.FromArgb(255, 200, 95);
        return isLight ? Color.FromArgb(28, 28, 28) : Color.FromArgb(242, 242, 242);
    }

    private string FormatDisplayPct(double? usedPct)
    {
        if (usedPct is null) return "--";
        double val = _settings.ShowRemaining ? MathEx.Clamp(100.0 - usedPct.Value, 0, 100) : MathEx.Clamp(usedPct.Value, 0, 100);
        return $"{Math.Round(val):0}%";
    }

    private static string FormatReset(DateTimeOffset? reset)
    {
        if (reset is null) return "";
        var diff = reset.Value - DateTimeOffset.Now;
        if (diff.TotalSeconds <= 0) return L.T("(即將重置)", "(resets now)");
        if (diff.TotalDays >= 1) return L.T($"({(int)diff.TotalDays}天{diff.Hours}小時後重置)", $"(resets in {(int)diff.TotalDays}d {diff.Hours}h)");
        if (diff.TotalHours >= 1) return L.T($"({(int)diff.TotalHours}小時{diff.Minutes}分後重置)", $"(resets in {(int)diff.TotalHours}h {diff.Minutes}m)");
        return L.T($"({Math.Max(1, diff.Minutes)}分後重置)", $"(resets in {Math.Max(1, diff.Minutes)}m)");
    }

    private static void ApplyAutoStart(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true);
            if (key is null) return;
            if (enable)
            {
                var exe = NativeDpi.GetCurrentExePath();
                if (!string.IsNullOrWhiteSpace(exe))
                {
                    key.SetValue(RunValueName, $"\"{exe}\"");
                }
            }
            else
            {
                key.DeleteValue(RunValueName, false);
            }
        }
        catch { }
    }

    private static Icon CreateTrayIcon()
    {
        using var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        using var b1 = new SolidBrush(Color.FromArgb(235, 155, 105));
        using var b2 = new SolidBrush(Color.FromArgb(120, 185, 255));
        g.FillRectangle(b1, 2, 3, 12, 4);
        g.FillRectangle(b2, 2, 9, 12, 4);
        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Dispose();
            _attachTimer.Dispose();
            _petBar.Dispose();
            _toolTip.Dispose();
            _trayIcon.Dispose();
            _menu.Dispose();
            _menuHost.Dispose();
        }
        base.Dispose(disposing);
    }
}
