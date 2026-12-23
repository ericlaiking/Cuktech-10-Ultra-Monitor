using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using Cuktech.Core.Updates;

namespace Cuktech.App.Services;

public enum UpdateStage
{
    Downloading,
    Verifying,
    Applying,
    Restarting
}

public readonly record struct UpdateDownloadProgress(
    UpdateStage Stage,
    int Percent,
    long BytesReceived,
    long TotalBytes
);

/// <summary>
/// Checks GitHub Releases for newer versions and performs safe, script-free in-place Windows App OTA
/// (streaming download + SHA-256 verification + atomic rename of running .exe + clean restart).
/// </summary>
public sealed class AppUpdateService
{
    public const string RepoOwner = "ericlaiking";
    public const string RepoName = "Cuktech-10-Ultra-Monitor";
    public const string RepoUrl = $"https://github.com/{RepoOwner}/{RepoName}";
    public const string ReleasesUrl = $"{RepoUrl}/releases";
    public const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";
    public const string ExpectedAssetName = "Cuktech10UltraMonitor.exe";

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Cuktech10UltraMonitor", CurrentVersionText.TrimStart('v')));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static Version CurrentVersion =>
        ReleaseMetadataParser.NormalizeVersion(
            typeof(AppUpdateService).Assembly.GetName().Version ??
            Assembly.GetEntryAssembly()?.GetName().Version);

    public static string CurrentVersionText =>
        $"v{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public ReleaseUpdateInfo? LastCheckedResult { get; private set; }

    public async Task<ReleaseUpdateInfo> CheckForUpdateAsync(CancellationToken ct = default)
    {
        using var reqCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        reqCts.CancelAfter(TimeSpan.FromSeconds(15));

        using var req = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApiUrl);
        req.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

        using var resp = await SharedHttp.SendAsync(req, reqCts.Token).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        string json = await resp.Content.ReadAsStringAsync(reqCts.Token).ConfigureAwait(false);

        var info = ReleaseMetadataParser.ParseGitHubLatestRelease(json, CurrentVersion, ExpectedAssetName);
        LastCheckedResult = info;
        return info;
    }

    public static bool CanSelfUpdateInPlace(out string exePath, out string reason)
    {
        exePath = Environment.ProcessPath ?? "";
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            reason = "Executable path not found.";
            return false;
        }

        string fileName = Path.GetFileName(exePath);
        if (fileName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            reason = "Running via dotnet host instead of published single-file EXE.";
            return false;
        }

        string? dir = Path.GetDirectoryName(exePath);
        if (string.IsNullOrWhiteSpace(dir))
        {
            reason = "Invalid application directory.";
            return false;
        }

        // Verify directory write permission before downloading
        string probeFile = Path.Combine(dir, $".cuktech_update_probe_{Environment.ProcessId}.tmp");
        try
        {
            File.WriteAllText(probeFile, "ok");
            File.Delete(probeFile);
            reason = "";
            return true;
        }
        catch (Exception ex)
        {
            reason = ex.Message;
            return false;
        }
    }

    public async Task DownloadAndApplyUpdateAsync(
        ReleaseUpdateInfo update,
        IProgress<UpdateDownloadProgress>? progress,
        Action requestAppExit,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.AssetDownloadUrl))
            throw new InvalidOperationException("Release does not contain a downloadable Windows EXE asset.");

        if (!CanSelfUpdateInPlace(out string exePath, out string denyReason))
            throw new UnauthorizedAccessException(denyReason);

        string newPath = exePath + ".new";
        string oldPath = exePath + ".old";

        try { if (File.Exists(newPath)) File.Delete(newPath); } catch { }

        try
        {
            // 1. Stream download to .new file
            using (var resp = await SharedHttp.GetAsync(update.AssetDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? update.AssetSizeBytes;
                await using var netStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var fileStream = new FileStream(newPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                byte[] buffer = new byte[65536];
                long received = 0;
                int lastReportedPct = -1;
                int read;
                while ((read = await netStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    int pct = total > 0 ? (int)Math.Clamp(received * 100L / total, 0, 100) : 0;
                    if (pct != lastReportedPct || received == total)
                    {
                        lastReportedPct = pct;
                        progress?.Report(new UpdateDownloadProgress(UpdateStage.Downloading, pct, received, total));
                    }
                }
            }

            // 2. Verify size & SHA-256 digest (provided natively by GitHub Releases API)
            progress?.Report(new UpdateDownloadProgress(UpdateStage.Verifying, 100, update.AssetSizeBytes, update.AssetSizeBytes));

            var fi = new FileInfo(newPath);
            if (update.AssetSizeBytes > 0 && fi.Length != update.AssetSizeBytes)
                throw new InvalidDataException($"Downloaded file size mismatch ({fi.Length} vs {update.AssetSizeBytes} bytes).");

            if (!string.IsNullOrWhiteSpace(update.AssetSha256))
            {
                await using var verifyStream = File.OpenRead(newPath);
                byte[] hashBytes = await SHA256.HashDataAsync(verifyStream, ct).ConfigureAwait(false);
                string actualHash = Convert.ToHexString(hashBytes).ToLowerInvariant();
                if (!string.Equals(actualHash, update.AssetSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("SHA-256 checksum verification failed.");
            }

            // 3. Atomic Windows in-place swap: rename running .exe -> .old, move .new -> .exe
            progress?.Report(new UpdateDownloadProgress(UpdateStage.Applying, 100, fi.Length, fi.Length));

            try { if (File.Exists(oldPath)) File.Delete(oldPath); } catch { }

            File.Move(exePath, oldPath, overwrite: true);
            try
            {
                File.Move(newPath, exePath, overwrite: true);
            }
            catch
            {
                // Rollback immediately if placing the new binary failed
                try
                {
                    if (!File.Exists(exePath) && File.Exists(oldPath))
                        File.Move(oldPath, exePath, overwrite: true);
                }
                catch { }
                throw;
            }

            // 4. Launch updated executable & gracefully exit current instance
            progress?.Report(new UpdateDownloadProgress(UpdateStage.Restarting, 100, fi.Length, fi.Length));

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--updated \"{oldPath}\"",
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? "",
                UseShellExecute = false
            };
            Process.Start(psi);

            requestAppExit();
        }
        catch
        {
            try { if (File.Exists(newPath)) File.Delete(newPath); } catch { }
            throw;
        }
    }

    public static void CleanupOldBinariesInBackground(string? explicitOldPath = null)
    {
        string? exePath = Environment.ProcessPath;
        var targets = new List<string>(3);
        if (!string.IsNullOrWhiteSpace(explicitOldPath))
            targets.Add(explicitOldPath);
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            targets.Add(exePath + ".old");
            targets.Add(exePath + ".new");
        }

        _ = Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                await Task.Delay(attempt == 0 ? 1200 : 1000).ConfigureAwait(false);
                bool anyRemaining = false;
                foreach (var path in targets.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (!File.Exists(path)) continue;
                    try
                    {
                        File.Delete(path);
                    }
                    catch
                    {
                        anyRemaining = true;
                    }
                }
                if (!anyRemaining) break;
            }
        });
    }

    public static void OpenUrlInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch { }
    }
}
