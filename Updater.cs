using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace TaskbarQuotaBar;

internal sealed class UpdateCheckResult
{
    public bool Ok { get; set; }
    public bool HasUpdate { get; set; }
    public string CurrentVersion { get; set; } = AppUpdater.CurrentVersion;
    public string? LatestVersion { get; set; }
    public string? DownloadUrl { get; set; }
    public string? Sha256Url { get; set; }
    public string? ReleaseNotes { get; set; }
    public string? Error { get; set; }
}

internal static class AppUpdater
{
    public const string CurrentVersion = "1.0.1";
    public const string RepoOwner = "z64220189988";
    public const string RepoName = "TaskbarQuotaBar";
    private const string AssetExeName = "TaskbarQuotaBar.exe";
    private const string AssetShaName = "TaskbarQuotaBar.exe.sha256";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"TaskbarQuotaBar/{CurrentVersion}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static async Task<UpdateCheckResult> CheckLatestAsync()
    {
        try
        {
            var url = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
            using var resp = await Http.GetAsync(url);
            if (!resp.IsSuccessStatusCode)
            {
                int code = (int)resp.StatusCode;
                return new UpdateCheckResult
                {
                    Ok = false,
                    Error = code == 404 ? "尚未發佈任何版本" : $"GitHub 回應錯誤 (HTTP {code})"
                };
            }

            var json = await resp.Content.ReadAsStringAsync();
            var root = JsonEx.ParseObject(json);
            if (root is null)
            {
                return new UpdateCheckResult { Ok = false, Error = "無法解析版本資訊" };
            }

            var tag = (JsonEx.GetString(root, "tag_name") ?? "").Trim();
            var latestStr = tag.TrimStart('v', 'V');
            if (!TryParseVersion(latestStr, out var latestVer) || !TryParseVersion(CurrentVersion, out var currentVer))
            {
                return new UpdateCheckResult { Ok = false, Error = $"版本格式無法辨識：{tag}" };
            }

            string? exeUrl = null;
            string? shaUrl = null;
            var assets = JsonEx.GetArray(root, "assets");
            if (assets is not null)
            {
                foreach (var item in assets)
                {
                    if (item is not Dictionary<string, object> asset) continue;
                    var name = JsonEx.GetString(asset, "name") ?? "";
                    var dl = JsonEx.GetString(asset, "browser_download_url");
                    if (string.IsNullOrWhiteSpace(dl)) continue;
                    if (name.Equals(AssetExeName, StringComparison.OrdinalIgnoreCase))
                        exeUrl = dl;
                    else if (name.Equals(AssetShaName, StringComparison.OrdinalIgnoreCase))
                        shaUrl = dl;
                }
            }

            return new UpdateCheckResult
            {
                Ok = true,
                HasUpdate = latestVer > currentVer && !string.IsNullOrWhiteSpace(exeUrl),
                CurrentVersion = CurrentVersion,
                LatestVersion = latestStr,
                DownloadUrl = exeUrl,
                Sha256Url = shaUrl,
                ReleaseNotes = JsonEx.GetString(root, "body")
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult { Ok = false, Error = ex.Message };
        }
    }

    public static async Task<(bool Ok, string? Error)> DownloadAndLaunchRelayAsync(UpdateCheckResult info)
    {
        if (string.IsNullOrWhiteSpace(info.DownloadUrl))
            return (false, "找不到新版執行檔下載連結");

        var currentExe = NativeDpi.GetCurrentExePath();
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
            return (false, "找不到目前執行檔路徑");

        var tempDir = Path.Combine(Path.GetTempPath(), "TaskbarQuotaBar_Update");
        Directory.CreateDirectory(tempDir);
        var stagedExe = Path.Combine(tempDir, $"TaskbarQuotaBar_{info.LatestVersion ?? "new"}.exe");

        try
        {
            // Download new executable
            using (var resp = await Http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                using var src = await resp.Content.ReadAsStreamAsync();
                using var dst = File.Create(stagedExe);
                await src.CopyToAsync(dst);
            }

            // Verify SHA-256 checksum if published alongside the release
            if (!string.IsNullOrWhiteSpace(info.Sha256Url))
            {
                var shaText = (await Http.GetStringAsync(info.Sha256Url)).Trim();
                var expectedHash = shaText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
                if (!string.IsNullOrWhiteSpace(expectedHash))
                {
                    var actualHash = ComputeSha256(stagedExe);
                    if (!actualHash.Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(stagedExe); } catch { }
                        return (false, "下載檔案驗證碼不符，已取消更新");
                    }
                }
            }

            // Launch hidden PowerShell relay script to wait for exit, swap exe, and relaunch
            int currentPid = Process.GetCurrentProcess().Id;
            var psScript = BuildRelayScript(currentPid, stagedExe, currentExe);
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand {encoded}",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(psi);
            return (true, null);
        }
        catch (Exception ex)
        {
            try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch { }
            return (false, ex.Message);
        }
    }

    private static string BuildRelayScript(int pid, string stagedExe, string targetExe)
    {
        string Esc(string s) => s.Replace("'", "''");
        return $@"
$ErrorActionPreference = 'SilentlyContinue'
try {{ Wait-Process -Id {pid} -Timeout 15 }} catch {{}}
Start-Sleep -Milliseconds 350
$src = '{Esc(stagedExe)}'
$dst = '{Esc(targetExe)}'
for ($i = 0; $i -lt 20; $i++) {{
    try {{
        Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
        Remove-Item -LiteralPath $src -Force
        Start-Process -FilePath $dst
        break
    }} catch {{
        Start-Sleep -Milliseconds 300
    }}
}}
";
    }

    public static string ComputeSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        var hash = sha.ComputeHash(fs);
        return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
    }

    private static bool TryParseVersion(string text, out Version version)
    {
        var clean = text.Split('-')[0];
        if (!clean.Contains('.')) clean += ".0";
        return Version.TryParse(clean, out version);
    }
}
