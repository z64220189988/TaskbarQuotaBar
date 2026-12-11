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
            return RunFetchTest().GetAwaiter().GetResult();
        }

        if (args.Any(a => a.Equals("--test-update", StringComparison.OrdinalIgnoreCase)))
        {
            return RunUpdateTest().GetAwaiter().GetResult();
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

    private static async Task<int> RunFetchTest()
    {
        var fetcher = new QuotaFetcher();
        var claude = await fetcher.FetchClaudeAsync();
        var ag = await fetcher.FetchAntigravityAsync();

        Console.WriteLine($"CLAUDE: ok={claude.Ok} 5h={claude.FiveHourPercent?.ToString("0.0") ?? "null"}% 7d={claude.SevenDayPercent?.ToString("0.0") ?? "null"}% err={claude.Error}");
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
    public string? Error { get; set; }
    public bool IsRateLimited { get; set; }
    public int? RetryAfterSeconds { get; set; }
    public bool IsCachedFallback { get; set; }
    public DateTimeOffset FetchedAt { get; set; } = DateTimeOffset.Now;
}

internal sealed class AppSettings
{
    public int ScreenIndex { get; set; } = -1;     // -1 = auto secondary
    public int OffsetX { get; set; } = 122;        // right next to Windows 11 weather widget
    public bool AutoStart { get; set; } = true;
    public bool ShowRemaining { get; set; } = false;
    public bool VerticalPerProvider { get; set; } = true;
    public bool ShowCat { get; set; } = true;
    public int PetScreenIndex { get; set; } = -1;  // independent screen for pet bar
    public int PetOffsetX { get; set; } = 374;     // default beside quota bar, freely draggable
    public List<PetConfig>? Pets { get; set; }
    // Legacy single-cat fields kept for seamless migration
    public int CatCoat { get; set; } = 0;
    public double CatHunger { get; set; } = 85.0;
    public double CatMood { get; set; } = 85.0;

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarQuotaBar", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonEx.Deserialize<AppSettings>(json) ?? new AppSettings();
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
        try
        {
            // Desktop-app sessions don't renew ~/.claude/.credentials.json, so renew it ourselves when expired
            var (token, refreshError) = await GetClaudeAccessTokenAsync(forceRefresh: false);
            if (string.IsNullOrWhiteSpace(token))
            {
                return new ProviderQuota { Ok = false, Error = refreshError ?? "找不到 Claude Code 登入憑證" };
            }

            var (resp, body) = await SendClaudeUsageAsync(token!);
            if (resp.StatusCode == HttpStatusCode.Unauthorized)
            {
                resp.Dispose();
                (token, refreshError) = await GetClaudeAccessTokenAsync(forceRefresh: true);
                if (string.IsNullOrWhiteSpace(token))
                {
                    return new ProviderQuota { Ok = false, Error = refreshError ?? "Claude 登入已失效" };
                }
                (resp, body) = await SendClaudeUsageAsync(token!);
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
                    IsRateLimited = status == 429,
                    RetryAfterSeconds = retrySec,
                    Error = status == 429 ? "暫時限流 (HTTP 429)" : $"HTTP {status}"
                };
            }

            var root = JsonEx.ParseObject(body);
            if (root is null)
            {
                return new ProviderQuota { Ok = false, Error = "回傳格式異常" };
            }

            var q = new ProviderQuota { Ok = true, FetchedAt = DateTimeOffset.Now };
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
            return new ProviderQuota { Ok = false, Error = ex.Message };
        }
    }

    private async Task<(HttpResponseMessage Resp, string Body)> SendClaudeUsageAsync(string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/api/oauth/usage");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("anthropic-beta", "oauth-2025-04-20");
        req.Headers.UserAgent.ParseAdd("TaskbarQuotaBar/1.0");
        var resp = await _http.SendAsync(req);
        var body = await resp.Content.ReadAsStringAsync();
        return (resp, body);
    }

    // Same OAuth client and token endpoint Claude Code itself uses to renew its login
    private const string ClaudeOAuthClientId = "9d1c250a-e61b-44d9-88ed-5944d1962f5e";
    private const string ClaudeOAuthTokenUrl = "https://platform.claude.com/v1/oauth/token";
    private static readonly SemaphoreSlim s_claudeRefreshLock = new(1, 1);

    private static string ClaudeCredentialsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", ".credentials.json");

    private sealed class ClaudeCredentials
    {
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public DateTimeOffset? ExpiresAt { get; set; }
        public bool IsExpiringSoon => ExpiresAt is DateTimeOffset e && e <= DateTimeOffset.Now.AddMinutes(2);
    }

    private static ClaudeCredentials? ReadClaudeCredentials()
    {
        if (!File.Exists(ClaudeCredentialsPath)) return null;
        var root = JsonEx.ParseObject(File.ReadAllText(ClaudeCredentialsPath));
        var oauth = JsonEx.GetObject(root, "claudeAiOauth");
        if (oauth is null) return null;

        DateTimeOffset? expiresAt = null;
        if (oauth.TryGetValue("expiresAt", out var raw) && raw is not null)
        {
            try { expiresAt = DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(raw, CultureInfo.InvariantCulture)); } catch { }
        }
        return new ClaudeCredentials
        {
            AccessToken = JsonEx.GetString(oauth, "accessToken"),
            RefreshToken = JsonEx.GetString(oauth, "refreshToken"),
            ExpiresAt = expiresAt
        };
    }

    private async Task<(string? Token, string? Error)> GetClaudeAccessTokenAsync(bool forceRefresh)
    {
        var creds = ReadClaudeCredentials();
        if (creds is null || string.IsNullOrWhiteSpace(creds.AccessToken)) return (null, null);
        if (!forceRefresh && !creds.IsExpiringSoon) return (creds.AccessToken, null);

        await s_claudeRefreshLock.WaitAsync();
        try
        {
            // Claude Code may have renewed it in the meantime; re-read before spending the refresh token
            var latest = ReadClaudeCredentials() ?? creds;
            if (latest.AccessToken != creds.AccessToken && !latest.IsExpiringSoon) return (latest.AccessToken, null);
            if (string.IsNullOrWhiteSpace(latest.RefreshToken)) return (null, "Claude 登入已過期，開一次 Claude Code 就會恢復");

            var payload = JsonEx.Serialize(new Dictionary<string, object>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = latest.RefreshToken!,
                ["client_id"] = ClaudeOAuthClientId
            });
            using var req = new HttpRequestMessage(HttpMethod.Post, ClaudeOAuthTokenUrl)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            req.Headers.UserAgent.ParseAdd("TaskbarQuotaBar/1.0");
            using var resp = await _http.SendAsync(req);
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                // Another process may have rotated the refresh token just now
                var again = ReadClaudeCredentials();
                if (again is not null && again.RefreshToken != latest.RefreshToken && !again.IsExpiringSoon)
                    return (again.AccessToken, null);
                return (null, (int)resp.StatusCode == 429
                    ? "Claude 登入更新被限流，稍後重試"
                    : "Claude 登入已過期，開一次 Claude Code 就會恢復");
            }

            var json = JsonEx.ParseObject(body);
            var newAccess = JsonEx.GetString(json, "access_token");
            if (string.IsNullOrWhiteSpace(newAccess)) return (null, "Claude 登入更新回傳格式異常");
            var newRefresh = JsonEx.GetString(json, "refresh_token");
            var expiresIn = JsonEx.GetDouble(json, "expires_in") ?? 3600;

            SaveClaudeCredentials(newAccess!, newRefresh, DateTimeOffset.Now.AddSeconds(expiresIn));
            return (newAccess, null);
        }
        catch (Exception ex)
        {
            return (null, $"Claude 登入更新失敗：{ex.Message}");
        }
        finally
        {
            s_claudeRefreshLock.Release();
        }
    }

    private static void SaveClaudeCredentials(string accessToken, string? refreshToken, DateTimeOffset expiresAt)
    {
        // Rewrite only the token fields and keep everything else Claude Code stores in the file
        var root = JsonEx.ParseObject(File.ReadAllText(ClaudeCredentialsPath)) ?? new Dictionary<string, object>();
        var oauth = JsonEx.GetObject(root, "claudeAiOauth") ?? new Dictionary<string, object>();
        oauth["accessToken"] = accessToken;
        if (!string.IsNullOrWhiteSpace(refreshToken)) oauth["refreshToken"] = refreshToken!;
        oauth["expiresAt"] = expiresAt.ToUnixTimeMilliseconds();
        root["claudeAiOauth"] = oauth;

        var tmp = ClaudeCredentialsPath + ".tmp";
        File.WriteAllText(tmp, JsonEx.Serialize(root), new UTF8Encoding(false));
        File.Copy(tmp, ClaudeCredentialsPath, overwrite: true);
        File.Delete(tmp);
    }

    public async Task<ProviderQuota> FetchAntigravityAsync()
    {
        try
        {
            var hubFiles = FindAntigravityHubFiles();
            if (hubFiles.Count == 0)
            {
                return new ProviderQuota { Ok = false, Error = "未偵測到 Antigravity 桌面服務" };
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

            return new ProviderQuota { Ok = false, Error = "Antigravity 服務未回應" };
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

            using var resp = await _insecureLocalHttp.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsStringAsync();
        }
        catch
        {
            return null;
        }
    }

    private static List<string> FindAntigravityHubFiles()
    {
        var dirs = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini", "antigravity", "daemon"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Antigravity", "daemon"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Antigravity", "daemon")
        };

        var files = new List<FileInfo>();
        foreach (var d in dirs)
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

    private readonly QuotaFetcher _fetcher = new();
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
    private bool _hiddenForFullscreen;

    public QuotaBarForm()
    {
        _settings = AppSettings.Load();
        _claude = LoadClaudeCache() ?? new ProviderQuota();
        ClearPassedWindows(_claude);
        ApplyAutoStart(_settings.AutoStart);

        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Width = GetQuotaWidth(false);
        Height = 40;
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
        });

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
        SystemEvents.UserPreferenceChanged += (_, _) => BeginInvoke((Action)RenderLayered);

        _pollTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
        _pollTimer.Tick += (_, _) => _ = RefreshQuotasAsync();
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

    private static void WriteDiag(string msg)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarQuotaBar");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "diag.log"), $"[{DateTime.Now:HH:mm:ss}] {msg}\r\n");
        }
        catch { }
    }

    private ContextMenuStrip BuildContextMenu()
    {
        var menu = new ContextMenuStrip();

        menu.Items.Add("立即重新整理", null, (_, _) => _ = RefreshQuotasAsync(forceClaude: true));

        var remainingItem = new ToolStripMenuItem("顯示剩餘 %（否則顯示已用 %）")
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

        var layoutItem = new ToolStripMenuItem("同 AI 上下排（取消為左右排）")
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

        _showPetMenuItem = new ToolStripMenuItem("顯示動物區")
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

        var screenMenu = new ToolStripMenuItem("切換螢幕");
        screenMenu.DropDownOpening += (_, _) =>
        {
            screenMenu.DropDownItems.Clear();
            var screens = Screen.AllScreens;
            for (int i = 0; i < screens.Length; i++)
            {
                int idx = i;
                var s = screens[i];
                var label = s.Primary ? $"螢幕 {i + 1}（主螢幕）" : $"螢幕 {i + 1}（副螢幕）";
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

        var autoStartItem = new ToolStripMenuItem("開機自動啟動")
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

        _updateMenuItem = new ToolStripMenuItem($"檢查更新 (v{AppUpdater.CurrentVersion})");
        _updateMenuItem.Click += (_, _) => _ = ManualCheckUpdateAsync();
        menu.Items.Add(_updateMenuItem);
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("結束", null, (_, _) =>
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
                        _updateMenuItem.Text = $"有新版 v{res.LatestVersion} 可更新！";
                    _trayIcon.ShowBalloonTip(
                        8000,
                        "TaskbarQuotaBar 有新版本",
                        $"發現新版 v{res.LatestVersion}（目前 v{res.CurrentVersion}），點此或右鍵選單即可一鍵更新",
                        ToolTipIcon.Info);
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
                _updateMenuItem.Text = "正在檢查更新...";

            var res = await AppUpdater.CheckLatestAsync();
            if (!res.Ok)
            {
                if (_updateMenuItem is not null)
                    _updateMenuItem.Text = $"檢查更新 (v{AppUpdater.CurrentVersion})";
                MessageBox.Show($"檢查更新失敗：{res.Error}", "TaskbarQuotaBar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!res.HasUpdate)
            {
                _pendingUpdate = null;
                if (_updateMenuItem is not null)
                    _updateMenuItem.Text = $"檢查更新 (v{AppUpdater.CurrentVersion})";
                MessageBox.Show($"目前已是最新版本 (v{res.CurrentVersion})。", "TaskbarQuotaBar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            _pendingUpdate = res;
            if (_updateMenuItem is not null)
                _updateMenuItem.Text = $"有新版 v{res.LatestVersion} 可更新！";
            await PromptAndApplyUpdateAsync(res);
        }
        finally
        {
            _isCheckingUpdate = false;
        }
    }

    private async Task PromptAndApplyUpdateAsync(UpdateCheckResult info)
    {
        var msg = $"發現新版本 v{info.LatestVersion}（目前 v{info.CurrentVersion}）。\n\n要立即下載並更新重開嗎？（原本的設定與寵物資料都會保留）";
        if (!string.IsNullOrWhiteSpace(info.ReleaseNotes))
        {
            var notes = info.ReleaseNotes!.Trim();
            if (notes.Length > 260) notes = notes.Substring(0, 260) + "...";
            msg += $"\n\n更新內容：\n{notes}";
        }

        var ans = MessageBox.Show(msg, "TaskbarQuotaBar 更新", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (ans != DialogResult.Yes) return;

        if (_updateMenuItem is not null)
            _updateMenuItem.Text = "正在下載更新...";

        var (ok, err) = await AppUpdater.DownloadAndLaunchRelayAsync(info);
        if (!ok)
        {
            if (_updateMenuItem is not null)
                _updateMenuItem.Text = $"有新版 v{info.LatestVersion} 可更新！";
            MessageBox.Show($"更新失敗：{err}", "TaskbarQuotaBar", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _petBar.SavePetsState();
        _petBar.Close();
        _trayIcon.Visible = false;
        Application.Exit();
    }

    private int GetTargetScreenIndex()
    {
        var screens = Screen.AllScreens;
        if (_settings.ScreenIndex >= 0 && _settings.ScreenIndex < screens.Length)
        {
            return _settings.ScreenIndex;
        }
        for (int i = 0; i < screens.Length; i++)
        {
            if (!screens[i].Primary) return i;
        }
        return 0;
    }

    private IntPtr FindTargetTaskbar(Screen screen)
    {
        if (screen.Primary)
        {
            return FindWindow("Shell_TrayWnd", null);
        }
        var secondary = FindWindow("Shell_SecondaryTrayWnd", null);
        if (secondary != IntPtr.Zero) return secondary;
        return FindWindow("Shell_TrayWnd", null);
    }

    private void AttachAndPosition()
    {
        if (!IsHandleCreated || IsDisposed) return;
        var screens = Screen.AllScreens;
        if (screens.Length == 0) return;

        var screen = screens[GetTargetScreenIndex()];
        var taskbarHwnd = FindTargetTaskbar(screen);

        int tbLeft, tbTop, tbWidth, tbHeight;
        if (taskbarHwnd != IntPtr.Zero && IsWindow(taskbarHwnd) && GetWindowRect(taskbarHwnd, out var rect))
        {
            tbLeft = rect.Left;
            tbTop = rect.Top;
            tbWidth = Math.Max(Width, rect.Right - rect.Left);
            tbHeight = rect.Bottom - rect.Top;
            if (tbHeight < 30 || tbHeight > 120) tbHeight = 48;
            if (_attachedTaskbar != taskbarHwnd)
            {
                SetWindowLongPtr(Handle, GWLP_HWNDPARENT, taskbarHwnd);
                _attachedTaskbar = taskbarHwnd;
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

        int absX = tbLeft + MathEx.Clamp(_settings.OffsetX, 0, Math.Max(0, tbWidth - Width));
        int absY = tbTop + Math.Max(0, (tbHeight - Height) / 2);

        SetWindowPos(Handle, HWND_TOPMOST, absX, absY, Width, Height, SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);
        WriteDiag($"TopMost screen={screen.DeviceName} tb=({tbLeft},{tbTop},{tbWidth}x{tbHeight}) absPos=({absX},{absY})");
    }

    private void EnsureAttached()
    {
        if (!IsHandleCreated || IsDisposed || _dragging) return;
        var screens = Screen.AllScreens;
        if (screens.Length > 0)
        {
            var screen = screens[GetTargetScreenIndex()];
            bool fs = FullscreenDetector.IsScreenFullscreen(screen, Handle, _petBar.IsHandleCreated ? _petBar.Handle : IntPtr.Zero);
            if (fs)
            {
                if (!_hiddenForFullscreen)
                {
                    _hiddenForFullscreen = true;
                    _toolTip.Hide(this);
                    ShowWindow(Handle, SW_HIDE);
                }
                return;
            }
            if (_hiddenForFullscreen)
            {
                _hiddenForFullscreen = false;
                ShowWindow(Handle, SW_SHOWNOACTIVATE);
                AttachAndPosition();
                RenderLayered();
                return;
            }
        }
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
        if (!_dragMoved) return;

        GetWindowRect(Handle, out var curRect);
        int curLeft = curRect.Left;
        int curTop = curRect.Top;
        var center = new Point(curLeft + Width / 2, curTop + Height / 2);
        var screens = Screen.AllScreens;
        var target = Screen.FromPoint(center);
        int idx = Array.FindIndex(screens, s => s.DeviceName == target.DeviceName);
        if (idx >= 0) _settings.ScreenIndex = idx;

        int tbLeft = target.Bounds.Left;
        int tbWidth = target.Bounds.Width;
        var tbHwnd = FindTargetTaskbar(target);
        if (tbHwnd != IntPtr.Zero && IsWindow(tbHwnd) && GetWindowRect(tbHwnd, out var tbRect))
        {
            tbLeft = tbRect.Left;
            tbWidth = Math.Max(Width, tbRect.Right - tbRect.Left);
        }

        _settings.OffsetX = MathEx.Clamp(curLeft - tbLeft, 0, Math.Max(0, tbWidth - Width));
        _settings.Save();
        AttachAndPosition();
    }

    private int GetQuotaWidth(bool expanded)
    {
        if (_settings.VerticalPerProvider)
            return expanded ? 294 : 242;
        return expanded ? 276 : 224;
    }

    private static string ClaudeCachePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarQuotaBar", "claude-cache.json");

    private static ProviderQuota? LoadClaudeCache()
    {
        try
        {
            if (!File.Exists(ClaudeCachePath)) return null;
            var obj = JsonEx.ParseObject(File.ReadAllText(ClaudeCachePath));
            if (obj is null) return null;
            var ok = obj.TryGetValue("Ok", out var okVal) && okVal is bool b && b;
            if (!ok) return null;

            return new ProviderQuota
            {
                Ok = true,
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
            Directory.CreateDirectory(Path.GetDirectoryName(ClaudeCachePath)!);
            var obj = new Dictionary<string, object?>
            {
                ["Ok"] = q.Ok,
                ["FiveHourPercent"] = q.FiveHourPercent,
                ["FiveHourReset"] = q.FiveHourReset?.ToString("O"),
                ["SevenDayPercent"] = q.SevenDayPercent,
                ["SevenDayReset"] = q.SevenDayReset?.ToString("O"),
                ["FetchedAt"] = q.FetchedAt.ToString("O")
            };
            File.WriteAllText(ClaudeCachePath, JsonEx.Serialize(obj));
        }
        catch { }
    }

    private async Task RefreshQuotasAsync(bool forceClaude = false)
    {
        if (_isFetching) return;
        _isFetching = true;
        try
        {
            var now = DateTimeOffset.Now;
            bool shouldPollClaude = forceClaude || now >= _nextClaudePoll;

            Task<ProviderQuota>? claudeTask = shouldPollClaude ? _fetcher.FetchClaudeAsync() : null;
            var agTask = _fetcher.FetchAntigravityAsync();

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
                    int waitSec = freshClaude.RetryAfterSeconds
                        ?? (freshClaude.IsRateLimited ? _claudeBackoffMinutes * 60 : 180);
                    if (freshClaude.IsRateLimited)
                    {
                        _claudeBackoffMinutes = Math.Min(15, _claudeBackoffMinutes + 5);
                    }
                    _nextClaudePoll = DateTimeOffset.Now.AddSeconds(waitSec);

                    if (_claude.Ok)
                    {
                        // Keep last valid numbers instead of wiping the display to '--'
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

            ClearPassedWindows(_claude);
            ClearPassedWindows(_antigravity);
            UpdateTooltip();
            RenderLayered();
        }
        finally
        {
            _isFetching = false;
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
        var mode = _settings.ShowRemaining ? "剩餘" : "已用";
        var sb = new StringBuilder();
        sb.AppendLine($"【Claude Code】（顯示：{mode} %）");
        if (_claude.Ok)
        {
            sb.AppendLine($"  5h: {FormatDisplayPct(_claude.FiveHourPercent)}  {FormatReset(_claude.FiveHourReset)}");
            sb.AppendLine($"  7d: {FormatDisplayPct(_claude.SevenDayPercent)}  {FormatReset(_claude.SevenDayReset)}");
            if (_claude.IsCachedFallback)
            {
                var minsLeft = Math.Max(1, (int)Math.Ceiling((_nextClaudePoll - DateTimeOffset.Now).TotalMinutes));
                var reason = _claude.IsRateLimited ? "限流退避中" : "暫時沿用紀錄";
                sb.AppendLine($"  ({reason}，紀錄時間 {_claude.FetchedAt:HH:mm}，約 {minsLeft} 分後重試)");
            }
        }
        else
        {
            var minsLeft = Math.Max(1, (int)Math.Ceiling((_nextClaudePoll - DateTimeOffset.Now).TotalMinutes));
            sb.AppendLine($"  抓取失敗: {_claude.Error ?? "未知錯誤"}（約 {minsLeft} 分後重試）");
        }

        sb.AppendLine();
        sb.AppendLine(string.IsNullOrWhiteSpace(_antigravity.Email)
            ? $"【Antigravity】（顯示：{mode} %）"
            : $"【Antigravity】({_antigravity.Email})");
        if (_antigravity.Ok)
        {
            sb.AppendLine($"  Gemini 5h: {FormatDisplayPct(_antigravity.FiveHourPercent)}  {FormatReset(_antigravity.FiveHourReset)}");
            sb.AppendLine($"  Gemini 7d: {FormatDisplayPct(_antigravity.SevenDayPercent)}  {FormatReset(_antigravity.SevenDayReset)}");
            if (_antigravity.ExtraFiveHourPercent.HasValue || _antigravity.ExtraSevenDayPercent.HasValue)
            {
                sb.AppendLine($"  Claude/GPT: 5h {FormatDisplayPct(_antigravity.ExtraFiveHourPercent)} / 7d {FormatDisplayPct(_antigravity.ExtraSevenDayPercent)}");
            }
        }
        else
        {
            sb.AppendLine($"  抓取失敗: {_antigravity.Error ?? "未知錯誤"}");
        }

        sb.Append($"\n最後更新: {DateTime.Now:HH:mm:ss}（按住拖動、右鍵開選單）");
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
        return ShouldShowShortReset(_claude.FiveHourPercent, _claude.FiveHourReset)
            || ShouldShowShortReset(_claude.SevenDayPercent, _claude.SevenDayReset)
            || ShouldShowShortReset(_antigravity.FiveHourPercent, _antigravity.FiveHourReset)
            || ShouldShowShortReset(_antigravity.SevenDayPercent, _antigravity.SevenDayReset);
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

        bool expanded = NeedsResetBadge();
        int targetWidth = GetQuotaWidth(expanded);
        if (Width != targetWidth)
        {
            Width = targetWidth;
            AttachAndPosition();
        }

        bool isLight = IsLightTaskbar();

        using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // Alpha = 1/255: visually 100% transparent over taskbar, while still clickable/draggable
            g.Clear(Color.FromArgb(1, 0, 0, 0));

            using var labelFont = new Font("Segoe UI", 8f, FontStyle.Regular);
            using var numFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            using var resetFont = new Font("Segoe UI", 7.5f, FontStyle.Regular);

            if (_settings.VerticalPerProvider)
            {
                int colW = expanded ? 142 : 116;
                DrawProviderColumn(g, 0, _claude, isClaude: true, labelFont, numFont, resetFont, expanded, isLight);

                int divX = colW + 4;
                var divColor = isLight ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(55, 255, 255, 255);
                using (var divPen = new Pen(divColor, 1f))
                {
                    g.DrawLine(divPen, divX, 6, divX, Height - 6);
                }

                DrawProviderColumn(g, colW + 10, _antigravity, isClaude: false, labelFont, numFont, resetFont, expanded, isLight);
            }
            else
            {
                DrawClaudeIcon(g, 13f, 11f, 5.2f);
                DrawRow(g, 0, 2, 18, _claude, labelFont, numFont, resetFont, expanded, isLight);

                DrawAntigravityIcon(g, 13f, 29f, 5.2f);
                DrawRow(g, 0, 20, 18, _antigravity, labelFont, numFont, resetFont, expanded, isLight);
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

    private void DrawProviderColumn(
        Graphics g,
        int baseX,
        ProviderQuota q,
        bool isClaude,
        Font labelFont,
        Font numFont,
        Font resetFont,
        bool expanded,
        bool isLight)
    {
        if (isClaude)
            DrawClaudeIcon(g, baseX + 11f, 20f, 6.2f);
        else
            DrawAntigravityIcon(g, baseX + 11f, 20f, 6.2f);

        using var leftFmt = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };
        using var rightFmt = new StringFormat
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };

        int metricX = baseX + 22;
        if (!q.Ok)
        {
            var errColor = isLight ? Color.FromArgb(245, 200, 45, 45) : Color.FromArgb(245, 235, 115, 115);
            using var errBrush = new SolidBrush(errColor);
            g.DrawString("5h  --", labelFont, errBrush, new RectangleF(metricX, 2, 88, 18), leftFmt);
            g.DrawString("7d  --", labelFont, errBrush, new RectangleF(metricX, 20, 88, 18), leftFmt);
            return;
        }

        DrawMetric(g, metricX, 2, 18, "5h", q.FiveHourPercent, q.FiveHourReset, labelFont, numFont, resetFont, leftFmt, rightFmt, expanded, isLight);
        DrawMetric(g, metricX, 20, 18, "7d", q.SevenDayPercent, q.SevenDayReset, labelFont, numFont, resetFont, leftFmt, rightFmt, expanded, isLight);
    }

    private void DrawRow(
        Graphics g,
        int baseX,
        int top,
        int rowHeight,
        ProviderQuota q,
        Font labelFont,
        Font numFont,
        Font resetFont,
        bool expanded,
        bool isLight)
    {
        using var leftFmt = new StringFormat
        {
            Alignment = StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };
        using var rightFmt = new StringFormat
        {
            Alignment = StringAlignment.Far,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.NoWrap
        };

        int secondX = baseX + (expanded ? 150 : 124);

        if (!q.Ok)
        {
            var errColor = isLight ? Color.FromArgb(245, 200, 45, 45) : Color.FromArgb(245, 235, 115, 115);
            using var errBrush = new SolidBrush(errColor);
            g.DrawString("5h  --", labelFont, errBrush, new RectangleF(baseX + 24, top, 88, rowHeight), leftFmt);
            g.DrawString("7d  --", labelFont, errBrush, new RectangleF(secondX, top, 88, rowHeight), leftFmt);
            return;
        }

        DrawMetric(g, baseX + 24, top, rowHeight, "5h", q.FiveHourPercent, q.FiveHourReset, labelFont, numFont, resetFont, leftFmt, rightFmt, expanded, isLight);
        DrawMetric(g, secondX, top, rowHeight, "7d", q.SevenDayPercent, q.SevenDayReset, labelFont, numFont, resetFont, leftFmt, rightFmt, expanded, isLight);
    }

    private void DrawMetric(
        Graphics g,
        int x,
        int top,
        int rowHeight,
        string label,
        double? usedPct,
        DateTimeOffset? resetAt,
        Font labelFont,
        Font numFont,
        Font resetFont,
        StringFormat leftFmt,
        StringFormat rightFmt,
        bool expanded,
        bool isLight)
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
                using var fillBrush = new SolidBrush(GetBarColor(usedPct.Value));
                using var fillPath = CreateRoundedRect(new RectangleF(barX, barY, Math.Min(fillW, barW), barH), 2.5f);
                g.FillPath(fillBrush, fillPath);
            }
        }

        int numX = barX + barW + 2;
        using var textBrush = new SolidBrush(GetTextColor(usedPct, isLight));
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
        if (diff.TotalSeconds <= 0) return "(即將重置)";
        if (diff.TotalDays >= 1) return $"({(int)diff.TotalDays}天{diff.Hours}小時後重置)";
        if (diff.TotalHours >= 1) return $"({(int)diff.TotalHours}小時{diff.Minutes}分後重置)";
        return $"({Math.Max(1, diff.Minutes)}分後重置)";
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
