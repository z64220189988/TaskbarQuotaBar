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
    // Read from the exe itself, so it can never disagree with the released file
    public static readonly string CurrentVersion = ReadOwnVersion();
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
                    Error = code == 404 ? L.T("尚未發佈任何版本", "No release published yet") : L.T($"GitHub 回應錯誤 (HTTP {code})", $"GitHub error (HTTP {code})")
                };
            }

            var json = await resp.Content.ReadAsStringAsync();
            var root = JsonEx.ParseObject(json);
            if (root is null)
            {
                return new UpdateCheckResult { Ok = false, Error = L.T("無法解析版本資訊", "Could not read the version info") };
            }

            var tag = (JsonEx.GetString(root, "tag_name") ?? "").Trim();
            var latestStr = tag.TrimStart('v', 'V');
            if (!TryParseVersion(latestStr, out var latestVer) || !TryParseVersion(CurrentVersion, out var currentVer))
            {
                return new UpdateCheckResult { Ok = false, Error = L.T($"版本格式無法辨識：{tag}", $"Unrecognized version: {tag}") };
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
            return (false, L.T("找不到新版執行檔下載連結", "The new version has no download link"));
        if (string.IsNullOrWhiteSpace(info.Sha256Url))
            return (false, L.T("新版沒有附驗證碼，為了安全不更新", "The new version has no checksum, so it was not installed"));

        var currentExe = NativeDpi.GetCurrentExePath();
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe))
            return (false, L.T("找不到目前執行檔路徑", "Could not find this program's file"));
        if (!CanWriteNextTo(currentExe))
            return (false, L.T(
                $"小工具所在的資料夾不能寫入，沒辦法換成新版：請把它搬到可寫入的資料夾（例如「文件」）再更新\n{Path.GetDirectoryName(currentExe)}",
                $"This program's folder is read-only, so it cannot be replaced: move it to a writable folder (for example Documents) and update again\n{Path.GetDirectoryName(currentExe)}"));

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

            // The downloaded file must match the published SHA-256 checksum
            var shaText = (await Http.GetStringAsync(info.Sha256Url)).Trim();
            var expectedHash = shaText.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            if (string.IsNullOrWhiteSpace(expectedHash) || !ComputeSha256(stagedExe).Equals(expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(stagedExe); } catch { }
                return (false, L.T("下載的檔案驗證碼不符，已取消更新", "The download did not match its checksum, update cancelled"));
            }

            // Launch hidden PowerShell relay script to wait for exit, swap exe, and relaunch
            int currentPid = Process.GetCurrentProcess().Id;
            var psScript = BuildRelayScript(currentPid, stagedExe, currentExe, FailedFlagPath, L.T(
                "沒辦法覆蓋小工具的檔案（可能被防毒軟體擋住），已經開回原本的版本",
                "Could not replace the program file (antivirus may be blocking it), so the previous version was started again"));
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

    private static string BuildRelayScript(int pid, string stagedExe, string targetExe, string failedFlag, string failedMessage)
    {
        string Esc(string s) => s.Replace("'", "''");
        return $@"
$ErrorActionPreference = 'SilentlyContinue'
try {{ Wait-Process -Id {pid} -Timeout 15 }} catch {{}}
Start-Sleep -Milliseconds 350
$src = '{Esc(stagedExe)}'
$dst = '{Esc(targetExe)}'
$done = $false
for ($i = 0; $i -lt 20; $i++) {{
    try {{
        Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
        $done = $true
        break
    }} catch {{
        Start-Sleep -Milliseconds 300
    }}
}}
Remove-Item -LiteralPath $src -Force
if (-not $done) {{
    # Leave a note for the old version to show, then bring it back
    Set-Content -LiteralPath '{Esc(failedFlag)}' -Value '{Esc(failedMessage)}' -Encoding UTF8
}}
Start-Process -FilePath $dst
";
    }

    private static string ReadOwnVersion()
    {
        var v = typeof(AppUpdater).Assembly.GetName().Version;
        return v is null ? "0.0.0" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
    }

    private static string FailedFlagPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskbarQuotaBar", "update-failed.txt");

    // The reason the last update failed, shown once on the next start
    public static string? TakeFailedUpdateReason()
    {
        try
        {
            if (!File.Exists(FailedFlagPath)) return null;
            var text = File.ReadAllText(FailedFlagPath).Trim();
            File.Delete(FailedFlagPath);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch { return null; }
    }

    // Whether an update can replace this program where it sits
    public static bool CanUpdateInPlace() => CanWriteNextTo(NativeDpi.GetCurrentExePath());

    public static string ReadOnlyFolderMessage => L.T(
        "小工具所在的資料夾不能寫入，要先把它搬到可寫入的資料夾（例如「文件」）才能更新",
        "This program's folder is read-only: move it to a writable folder (for example Documents) to update");

    private static bool CanWriteNextTo(string exePath)
    {
        try
        {
            var probe = Path.Combine(Path.GetDirectoryName(exePath)!, $".tqb-write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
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
