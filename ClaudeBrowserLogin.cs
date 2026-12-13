using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace TaskbarQuotaBar;

// Signs a Claude account in to the quota bar itself, the same way Claude Code signs in: the browser opens
// Claude's own sign-in page, the user approves, and the login is kept (encrypted) for that account.
// Then switching accounts in the Claude desktop app is followed with nothing else to do.
internal static partial class ClaudeAuth
{
    // Claude Code's own sign-in page for Claude subscriptions
    private const string AuthorizeUrl = "https://claude.com/cai/oauth/authorize";
    private const string LoginScopes = "org:create_api_key user:profile user:inference user:sessions:claude_code user:mcp_servers";

    public sealed class LoginResult
    {
        public bool Ok { get; set; }
        public string? Email { get; set; }
        public string? AccountUuid { get; set; }
        public string? Error { get; set; }
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string RandomToken(int bytes)
    {
        var b = new byte[bytes];
        using var rng = RandomNumberGenerator.Create();
        rng.GetBytes(b);
        return Base64Url(b);
    }

    public static async Task<LoginResult> SignInWithBrowserAsync(HttpClient http, TimeSpan timeout)
    {
        var verifier = RandomToken(32);
        string challenge;
        using (var sha = SHA256.Create()) challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        var state = RandomToken(32);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var redirect = $"http://localhost:{port}/callback";
            var url = AuthorizeUrl
                + "?code=true"
                + "&client_id=" + Uri.EscapeDataString(OAuthClientId)
                + "&response_type=code"
                + "&redirect_uri=" + Uri.EscapeDataString(redirect)
                + "&scope=" + Uri.EscapeDataString(LoginScopes)
                + "&code_challenge=" + Uri.EscapeDataString(challenge)
                + "&code_challenge_method=S256"
                + "&state=" + Uri.EscapeDataString(state);
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

            var code = await WaitForCodeAsync(listener, state, timeout);
            if (code is null) return new LoginResult { Error = L.T("沒有完成登入（逾時或取消）", "Sign-in was not completed (timed out or cancelled)") };

            var payload = JsonEx.Serialize(new Dictionary<string, object>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirect,
                ["client_id"] = OAuthClientId,
                ["code_verifier"] = verifier,
                ["state"] = state
            });
            using var req = new HttpRequestMessage(HttpMethod.Post, OAuthTokenUrl)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            req.Headers.UserAgent.ParseAdd($"TaskbarQuotaBar/{AppUpdater.CurrentVersion}");
            using var resp = await http.SendAsync(req);
            var body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                return new LoginResult { Error = L.T($"登入失敗（HTTP {(int)resp.StatusCode}）", $"Sign-in failed (HTTP {(int)resp.StatusCode})") };

            var json = JsonEx.ParseObject(body);
            var access = JsonEx.GetString(json, "access_token");
            if (string.IsNullOrWhiteSpace(access)) return new LoginResult { Error = L.T("登入失敗（回傳格式異常）", "Sign-in failed (unexpected response)") };
            var expiresIn = JsonEx.GetDouble(json, "expires_in") ?? 3600;

            // Which account was signed in: from the answer itself, else ask Anthropic
            var account = JsonEx.GetObject(json, "account");
            var uuid = JsonEx.GetString(account, "uuid") ?? await ResolveAccountAsync(http, access!);
            var email = JsonEx.GetString(account, "email_address") ?? JsonEx.GetString(account, "email");
            if (string.IsNullOrWhiteSpace(uuid)) return new LoginResult { Error = L.T("登入成功，但確認不了是哪個帳號，請再試一次", "Signed in, but could not tell which account; please try again") };

            SaveStored(uuid!, new Stored
            {
                AccessToken = access,
                RefreshToken = JsonEx.GetString(json, "refresh_token"),
                ExpiresAtMs = DateTimeOffset.Now.AddSeconds(expiresIn).ToUnixTimeMilliseconds(),
                Email = email ?? LoadStored(uuid!)?.Email
            });
            return new LoginResult { Ok = true, AccountUuid = uuid, Email = email };
        }
        catch (Exception ex)
        {
            return new LoginResult { Error = L.T($"登入失敗：{ex.Message}", $"Sign-in failed: {ex.Message}") };
        }
        finally
        {
            listener.Stop();
        }
    }

    // Waits for the browser to come back to http://localhost:port/callback?code=...&state=...
    private static async Task<string?> WaitForCodeAsync(TcpListener listener, string state, TimeSpan timeout)
    {
        var deadline = DateTime.Now + timeout;
        while (DateTime.Now < deadline)
        {
            var accept = listener.AcceptTcpClientAsync();
            var done = await Task.WhenAny(accept, Task.Delay(deadline - DateTime.Now));
            if (done != accept) return null;

            using var client = accept.Result;
            using var stream = client.GetStream();
            var buf = new byte[8192];
            int n = await stream.ReadAsync(buf, 0, buf.Length);
            var request = Encoding.ASCII.GetString(buf, 0, n);
            var firstLine = request.Split('\n')[0];
            var parts = firstLine.Split(' ');
            if (parts.Length < 2 || !parts[1].StartsWith("/callback", StringComparison.Ordinal))
            {
                await Respond(stream, 404, "");
                continue;
            }

            var query = ParseQuery(parts[1]);
            query.TryGetValue("code", out var code);
            query.TryGetValue("state", out var gotState);
            bool ok = !string.IsNullOrEmpty(code) && gotState == state;
            await Respond(stream, 200, ok
                ? L.T("已登入，可以關掉這個分頁，回到工作列看額度。", "Signed in. You can close this tab and check the taskbar.")
                : L.T("沒有完成登入，請回到工作列再試一次。", "Sign-in was not completed. Please try again from the taskbar."));
            return ok ? code : null;
        }
        return null;
    }

    private static Dictionary<string, string> ParseQuery(string target)
    {
        var result = new Dictionary<string, string>();
        int q = target.IndexOf('?');
        if (q < 0) return result;
        foreach (var pair in target.Substring(q + 1).Split('&'))
        {
            var kv = pair.Split(new[] { '=' }, 2);
            if (kv.Length == 2) result[Uri.UnescapeDataString(kv[0])] = Uri.UnescapeDataString(kv[1].Replace('+', ' '));
        }
        return result;
    }

    private static async Task Respond(NetworkStream stream, int status, string message)
    {
        var html = $"<!doctype html><meta charset=\"utf-8\"><title>TaskbarQuotaBar</title><body style=\"font-family:sans-serif;padding:40px\"><p>{WebUtility.HtmlEncode(message)}</p></body>";
        var bytes = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head, 0, head.Length);
        await stream.WriteAsync(bytes, 0, bytes.Length);
    }
}
