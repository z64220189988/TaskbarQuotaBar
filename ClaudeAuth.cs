using System.Globalization;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace TaskbarQuotaBar;

internal sealed class ClaudeAccount
{
    public string Uuid { get; set; } = "";
    public string? Email { get; set; }
}

internal sealed class ClaudeLogin
{
    public string? AccessToken { get; set; }
    public string? RefreshToken { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public string? AccountUuid { get; set; }
    public bool IsExpiringSoon => ExpiresAt is DateTimeOffset e && e <= DateTimeOffset.Now.AddMinutes(2);
}

// Where Claude Code keeps its files, following the same rules Claude Code itself uses
internal static class ClaudePaths
{
    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private static string? EnvConfigDir
    {
        get
        {
            var v = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            return string.IsNullOrWhiteSpace(v) ? null : Environment.ExpandEnvironmentVariables(v!.Trim());
        }
    }

    public static string ConfigDir => EnvConfigDir ?? Path.Combine(Home, ".claude");

    public static string CredentialsPath => Path.Combine(ConfigDir, ".credentials.json");

    public static string GlobalConfigPath
    {
        get
        {
            var legacy = Path.Combine(ConfigDir, ".config.json");
            if (File.Exists(legacy)) return legacy;
            return Path.Combine(EnvConfigDir ?? Home, ".claude.json");
        }
    }

    public static bool LooksInstalled => Directory.Exists(ConfigDir) || File.Exists(GlobalConfigPath);
}

internal static partial class ClaudeAuth
{
    // Same OAuth client and token endpoint Claude Code itself uses to renew its login
    private const string OAuthClientId = "9d1c250a-e61b-44d9-88ed-5944d1962f5e";
    private const string OAuthTokenUrl = "https://platform.claude.com/v1/oauth/token";
    private static readonly SemaphoreSlim s_refreshLock = new(1, 1);
    private static readonly byte[] s_entropy = Encoding.UTF8.GetBytes("TaskbarQuotaBar.ClaudeLogin");

    // Test mode only: pretend Claude is on this account
    public static string? OverrideAccountUuid { get; set; }

    // TQB_ACCOUNTS_DIR lets tests use an empty folder of saved sign-ins without touching the real one
    private static string StoreDir =>
        Environment.GetEnvironmentVariable("TQB_ACCOUNTS_DIR") is { Length: > 0 } dir ? dir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarQuotaBar", "accounts");

    // The account Claude is using right now (desktop app and CLI both record it in the global config)
    public static ClaudeAccount? ReadCurrentAccount()
    {
        if (!string.IsNullOrWhiteSpace(OverrideAccountUuid))
            return new ClaudeAccount { Uuid = OverrideAccountUuid!, Email = LoadStored(OverrideAccountUuid!)?.Email };
        try
        {
            var path = ClaudePaths.GlobalConfigPath;
            if (!File.Exists(path)) return null;
            var block = JsonScan.ExtractObject(File.ReadAllText(path), "oauthAccount");
            var obj = JsonEx.ParseObject(block);
            var uuid = JsonEx.GetString(obj, "accountUuid");
            if (string.IsNullOrWhiteSpace(uuid)) return null;
            return new ClaudeAccount { Uuid = uuid!, Email = JsonEx.GetString(obj, "emailAddress") };
        }
        catch
        {
            return null;
        }
    }

    public static ClaudeLogin? ReadFileLogin()
    {
        try
        {
            var path = ClaudePaths.CredentialsPath;
            if (!File.Exists(path)) return null;
            var oauth = JsonEx.GetObject(JsonEx.ParseObject(File.ReadAllText(path)), "claudeAiOauth");
            if (oauth is null) return null;
            var login = new ClaudeLogin
            {
                AccessToken = JsonEx.GetString(oauth, "accessToken"),
                RefreshToken = JsonEx.GetString(oauth, "refreshToken"),
                ExpiresAt = ParseMs(oauth.TryGetValue("expiresAt", out var raw) ? raw : null),
                AccountUuid = JsonEx.GetString(oauth, "accountUuid")
            };
            return string.IsNullOrWhiteSpace(login.AccessToken) ? null : login;
        }
        catch
        {
            return null;
        }
    }

    private static DateTimeOffset? ParseMs(object? raw)
    {
        if (raw is null) return null;
        try { return DateTimeOffset.FromUnixTimeMilliseconds(Convert.ToInt64(raw, CultureInfo.InvariantCulture)); } catch { return null; }
    }

    private sealed class Stored
    {
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
        public long ExpiresAtMs { get; set; }
        public string? Email { get; set; }
    }

    private static string StorePath(string uuid)
    {
        var safe = new string(uuid.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
        return Path.Combine(StoreDir, safe + ".bin");
    }

    private static Stored? LoadStored(string uuid)
    {
        try
        {
            var path = StorePath(uuid);
            if (!File.Exists(path)) return null;
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(path), s_entropy, DataProtectionScope.CurrentUser);
            return JsonEx.Deserialize<Stored>(Encoding.UTF8.GetString(plain));
        }
        catch
        {
            return null;
        }
    }

    private static readonly object s_storeLock = new();

    private static void SaveStored(string uuid, Stored s)
    {
        lock (s_storeLock)
        try
        {
            Directory.CreateDirectory(StoreDir);
            var cipher = ProtectedData.Protect(Encoding.UTF8.GetBytes(JsonEx.Serialize(s)), s_entropy, DataProtectionScope.CurrentUser);
            var path = StorePath(uuid);
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(tmp, cipher);
            File.Copy(tmp, path, overwrite: true);
            File.Delete(tmp);
        }
        catch { }
    }

    // The account whose saved sign-in was written last, i.e. the one most recently signed in
    private static string? NewestStoredAccount()
    {
        try
        {
            if (!Directory.Exists(StoreDir)) return null;
            foreach (var f in new DirectoryInfo(StoreDir).GetFiles("*.bin").OrderByDescending(f => f.LastWriteTimeUtc))
            {
                var uuid = Path.GetFileNameWithoutExtension(f.Name);
                var s = LoadStored(uuid);
                if (s is not null && !string.IsNullOrWhiteSpace(s.AccessToken) && !IsDead(s.RefreshToken)) return uuid;
            }
        }
        catch { }
        return null;
    }

    // Renewals Anthropic refused for good; not tried again until that login is replaced
    private static readonly HashSet<string> s_deadRefresh = new();
    // Account behind a login file that does not say which account it is, as Anthropic reported it
    private static readonly Dictionary<string, string> s_tokenAccount = new();

    // Called every minute and whenever the CLI login file changes, so every account signed in once is kept
    private static readonly object s_rememberLock = new();

    public static void RememberFileLogin()
    {
        lock (s_rememberLock)
        try
        {
            var file = ReadFileLogin();
            if (file is null) return;
            if (string.IsNullOrWhiteSpace(file.AccountUuid))
            {
                lock (s_tokenAccount) file.AccountUuid = s_tokenAccount.TryGetValue(file.AccessToken!, out var u) ? u : null;
            }
            RememberFileLogin(file, ReadCurrentAccount());
        }
        catch { }
    }

    // Keep a private copy of whichever account the CLI login file holds, so switching back to it later still works
    private static void RememberFileLogin(ClaudeLogin file, ClaudeAccount? current)
    {
        if (string.IsNullOrWhiteSpace(file.AccountUuid)) return;
        var existing = LoadStored(file.AccountUuid!);
        if (existing is not null && existing.AccessToken == file.AccessToken && existing.RefreshToken == file.RefreshToken) return;
        // A newer login made by clicking the bar must not be replaced by an older one still sitting in the CLI file
        if (existing is not null && !string.IsNullOrWhiteSpace(existing.AccessToken) && !IsNewer(file, existing)) return;
        var email = current is not null && current.Uuid == file.AccountUuid ? current.Email : existing?.Email;
        SaveStored(file.AccountUuid!, new Stored
        {
            AccessToken = file.AccessToken,
            RefreshToken = file.RefreshToken,
            ExpiresAtMs = file.ExpiresAt?.ToUnixTimeMilliseconds() ?? 0,
            Email = email
        });
    }

    public sealed class TokenResult
    {
        public string? Token { get; set; }
        public string? Error { get; set; }
        public ClaudeAccount? Account { get; set; }
        public bool NeedsLogin { get; set; }      // no usable login for this account: the user has to sign in
        public bool RateLimited { get; set; }     // temporary: keep old numbers and wait longer
    }

    public static async Task<TokenResult> GetAccessTokenAsync(HttpClient http, bool forceRefresh)
    {
        var current = ReadCurrentAccount();
        var file = ReadFileLogin();

        // Older Claude Code versions do not write the account into the login file: ask Anthropic once
        if (file is not null && string.IsNullOrWhiteSpace(file.AccountUuid) && current is not null)
        {
            file.AccountUuid = await ResolveAccountAsync(http, file.AccessToken!);
            if (string.IsNullOrWhiteSpace(file.AccountUuid))
            {
                // An expired login can't say whose it is: ignore it and use this account's own sign-in instead
                if (file.IsExpiringSoon) file = null;
                else return new TokenResult { Account = current, Error = L.T("暫時確認不了命令列登入的是哪個帳號，稍後重試", "Could not confirm which account the CLI is signed in to, retrying later") };
            }
        }
        if (file is not null) RememberFileLogin(file, current);

        bool fileMatches = file is not null && (current is null || file.AccountUuid == current.Uuid);
        if (fileMatches)
        {
            var account = current ?? (string.IsNullOrWhiteSpace(file!.AccountUuid) ? null : new ClaudeAccount { Uuid = file.AccountUuid!, Email = LoadStored(file.AccountUuid!)?.Email });
            var mine = string.IsNullOrWhiteSpace(file!.AccountUuid) ? null : LoadStored(file.AccountUuid!);
            bool storeUsable = mine is not null && !string.IsNullOrWhiteSpace(mine.AccessToken)
                && mine.RefreshToken != file.RefreshToken && !IsDead(mine.RefreshToken);
            bool preferStore = storeUsable && !IsNewer(file, mine!);

            // Same account in both: use whichever login is newer, so a sign-in made by clicking the bar is used
            // even while the CLI file still holds an older one that Anthropic no longer renews; if that one is
            // refused, the other one is tried before asking for a new sign-in
            var r = preferStore
                ? await FromStoreAsync(http, file.AccountUuid!, mine!, forceRefresh)
                : await FromFileAsync(http, file, forceRefresh);
            if (r.NeedsLogin)
            {
                if (preferStore && !IsDead(file.RefreshToken)) r = await FromFileAsync(http, file, forceRefresh);
                else if (!preferStore && storeUsable) r = await FromStoreAsync(http, file.AccountUuid!, mine!, forceRefresh);
            }
            r.Account = account;
            return r;
        }

        if (current is null)
        {
            // Claude has no account on record yet (CLI never signed in): use the account last signed in by clicking the bar
            var uuid = NewestStoredAccount();
            if (uuid is not null)
            {
                var latest = LoadStored(uuid)!;
                var res0 = await FromStoreAsync(http, uuid, latest, forceRefresh);
                res0.Account = new ClaudeAccount { Uuid = uuid, Email = latest.Email };
                return res0;
            }
            // Nothing of Claude on this PC at all: plain "--", nothing to sign in to
            if (!ClaudePaths.LooksInstalled)
                return new TokenResult { Error = L.T("這台電腦沒有 Claude Code", "Claude Code is not on this PC") };
            return new TokenResult { NeedsLogin = true, Error = NotLoggedInMessage(null) };
        }

        var stored = LoadStored(current.Uuid);
        if (stored is null || string.IsNullOrWhiteSpace(stored.AccessToken))
            return new TokenResult { Account = current, NeedsLogin = true, Error = NotLoggedInMessage(current.Email) };

        if (!string.IsNullOrWhiteSpace(current.Email) && stored.Email != current.Email)
        {
            stored.Email = current.Email;
            SaveStored(current.Uuid, stored);
        }

        var res = await FromStoreAsync(http, current.Uuid, stored, forceRefresh);
        res.Account = current;
        return res;
    }

    private static async Task<string?> ResolveAccountAsync(HttpClient http, string accessToken)
    {
        lock (s_tokenAccount)
            if (s_tokenAccount.TryGetValue(accessToken, out var known)) return known;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.anthropic.com/api/oauth/profile");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
            req.Headers.Add("anthropic-beta", "oauth-2025-04-20");
            req.Headers.UserAgent.ParseAdd($"TaskbarQuotaBar/{AppUpdater.CurrentVersion}");
            using var resp = await HttpGuard.SendAsync(http, req);
            if (!resp.IsSuccessStatusCode) return null;
            var uuid = JsonEx.GetString(JsonEx.GetObject(JsonEx.ParseObject(await resp.Content.ReadAsStringAsync()), "account"), "uuid");
            if (string.IsNullOrWhiteSpace(uuid)) return null;
            lock (s_tokenAccount) s_tokenAccount[accessToken] = uuid!;
            return uuid;
        }
        catch
        {
            return null;
        }
    }

    // The account's email is already in the hover title, so the message does not repeat it
    public static string NotLoggedInMessage(string? email) => L.T(
        "這個帳號還沒登入：點一下額度條，在瀏覽器按授權",
        "This account is not signed in yet: click the bar, then approve in the browser");

    private static string ExpiredMessage => L.T(
        "這個帳號的登入已失效：點一下額度條，在瀏覽器按授權",
        "This account's sign-in has expired: click the bar, then approve in the browser");

    private static string TemporaryMessage(string detail) => L.T(
        $"暫時無法更新 Claude 登入（{detail}），稍後重試",
        $"Could not renew Claude sign-in right now ({detail}), retrying later");

    private static string RateLimitedMessage => L.T("Claude 登入更新被限流，稍後重試", "Claude sign-in renewal is rate limited, retrying later");

    // Sorts a failed renewal: refused for good (sign in again), rate limited, or a passing problem
    private static TokenResult Failed(int status, string refreshToken, Action? onDead = null)
    {
        if (status is 400 or 401 or 403)
        {
            lock (s_deadRefresh) s_deadRefresh.Add(refreshToken);
            onDead?.Invoke();
            return new TokenResult { NeedsLogin = true, Error = ExpiredMessage };
        }
        if (status == 429) return new TokenResult { RateLimited = true, Error = RateLimitedMessage };
        return new TokenResult { Error = TemporaryMessage(status > 0 ? $"HTTP {status}" : L.T("回傳格式異常", "unexpected response")) };
    }

    // A renewed or new login always expires later than the one it replaces
    private static bool IsNewer(ClaudeLogin file, Stored stored) =>
        (file.ExpiresAt?.ToUnixTimeMilliseconds() ?? 0) > stored.ExpiresAtMs;

    private static bool IsDead(string? refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return true;
        lock (s_deadRefresh) return s_deadRefresh.Contains(refreshToken!);
    }

    private static async Task<TokenResult> FromFileAsync(HttpClient http, ClaudeLogin creds, bool forceRefresh)
    {
        if (!forceRefresh && !creds.IsExpiringSoon) return new TokenResult { Token = creds.AccessToken };

        await s_refreshLock.WaitAsync();
        try
        {
            // Claude Code may have renewed it in the meantime; re-read before spending the refresh token
            var latest = ReadFileLogin() ?? creds;
            if (latest.AccessToken != creds.AccessToken && !latest.IsExpiringSoon) return new TokenResult { Token = latest.AccessToken };
            if (IsDead(latest.RefreshToken)) return new TokenResult { NeedsLogin = true, Error = ExpiredMessage };

            var (ok, access, refresh, expiresAt, status) = await RefreshAsync(http, latest.RefreshToken!);
            if (!ok)
            {
                // Another process may have rotated the refresh token just now
                var again = ReadFileLogin();
                if (again is not null && again.RefreshToken != latest.RefreshToken && !again.IsExpiringSoon)
                    return new TokenResult { Token = again.AccessToken };
                return Failed(status, latest.RefreshToken!);
            }

            SaveFileLogin(access!, refresh, expiresAt);
            RememberFileLogin();
            return new TokenResult { Token = access };
        }
        catch (Exception ex)
        {
            return new TokenResult { Error = TemporaryMessage(ex.Message) };
        }
        finally
        {
            s_refreshLock.Release();
        }
    }

    private static async Task<TokenResult> FromStoreAsync(HttpClient http, string uuid, Stored stored, bool forceRefresh)
    {
        var expiresAt = stored.ExpiresAtMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(stored.ExpiresAtMs) : (DateTimeOffset?)null;
        bool expiring = expiresAt is DateTimeOffset e && e <= DateTimeOffset.Now.AddMinutes(2);
        if (!forceRefresh && !expiring) return new TokenResult { Token = stored.AccessToken };
        if (IsDead(stored.RefreshToken)) return new TokenResult { NeedsLogin = true, Error = ExpiredMessage };

        await s_refreshLock.WaitAsync();
        try
        {
            var (ok, access, refresh, newExpiry, status) = await RefreshAsync(http, stored.RefreshToken!);
            if (!ok)
            {
                // A copy Anthropic no longer accepts is useless: drop it so this account asks for a new sign-in
                return Failed(status, stored.RefreshToken!, () => { try { File.Delete(StorePath(uuid)); } catch { } });
            }

            stored.AccessToken = access;
            if (!string.IsNullOrWhiteSpace(refresh)) stored.RefreshToken = refresh;
            stored.ExpiresAtMs = newExpiry.ToUnixTimeMilliseconds();
            SaveStored(uuid, stored);
            return new TokenResult { Token = access };
        }
        catch (Exception ex)
        {
            return new TokenResult { Error = TemporaryMessage(ex.Message) };
        }
        finally
        {
            s_refreshLock.Release();
        }
    }

    private static async Task<(bool Ok, string? Access, string? Refresh, DateTimeOffset ExpiresAt, int Status)> RefreshAsync(HttpClient http, string refreshToken)
    {
        var payload = JsonEx.Serialize(new Dictionary<string, object>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = OAuthClientId
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, OAuthTokenUrl)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        req.Headers.UserAgent.ParseAdd($"TaskbarQuotaBar/{AppUpdater.CurrentVersion}");
        using var resp = await HttpGuard.SendAsync(http, req);
        var body = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) return (false, null, null, default, (int)resp.StatusCode);

        var json = JsonEx.ParseObject(body);
        var access = JsonEx.GetString(json, "access_token");
        if (string.IsNullOrWhiteSpace(access)) return (false, null, null, default, 0);
        var expiresIn = JsonEx.GetDouble(json, "expires_in") ?? 3600;
        return (true, access, JsonEx.GetString(json, "refresh_token"), DateTimeOffset.Now.AddSeconds(expiresIn), 200);
    }

    private static void SaveFileLogin(string accessToken, string? refreshToken, DateTimeOffset expiresAt)
    {
        // Rewrite only the token fields and keep everything else Claude Code stores in the file
        var path = ClaudePaths.CredentialsPath;
        var root = JsonEx.ParseObject(File.ReadAllText(path)) ?? new Dictionary<string, object>();
        var oauth = JsonEx.GetObject(root, "claudeAiOauth") ?? new Dictionary<string, object>();
        oauth["accessToken"] = accessToken;
        if (!string.IsNullOrWhiteSpace(refreshToken)) oauth["refreshToken"] = refreshToken!;
        oauth["expiresAt"] = expiresAt.ToUnixTimeMilliseconds();
        root["claudeAiOauth"] = oauth;

        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonEx.Serialize(root), new UTF8Encoding(false));
        File.Copy(tmp, path, overwrite: true);
        File.Delete(tmp);
    }
}

internal static class JsonScan
{
    // Pull one object out of a big JSON file without parsing the whole thing
    public static string? ExtractObject(string json, string key)
    {
        var marker = "\"" + key + "\"";
        int i = json.IndexOf(marker, StringComparison.Ordinal);
        if (i < 0) return null;
        i += marker.Length;
        while (i < json.Length && (char.IsWhiteSpace(json[i]) || json[i] == ':')) i++;
        if (i >= json.Length || json[i] != '{') return null; // e.g. "oauthAccount": null

        int depth = 0;
        bool inString = false;
        for (int j = i; j < json.Length; j++)
        {
            char c = json[j];
            if (inString)
            {
                if (c == '\\') j++;
                else if (c == '"') inString = false;
                continue;
            }
            if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0) return json.Substring(i, j - i + 1);
            }
        }
        return null;
    }
}
