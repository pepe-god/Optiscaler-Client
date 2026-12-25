using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Common;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services;

public class OptiscalerManagementService
{
    private string _repoOwner = "cdozdil";
    private string _repoName = "OptiScaler";
    private readonly string _cacheDir;
    private readonly string _versionFile;
    private string _configFile;
    private HttpClient _httpClient => NetworkService.GetHttpClient();

    public string? CurrentLocalVersion { get; private set; }
    public bool IsUpdateAvailable { get; private set; }
    public string? LatestRemoteVersion { get; private set; }

    public event Action? OnStatusChanged;

    public OptiscalerManagementService()
    {
        var baseDir = AppPaths.GetAppDataRoot();
        _cacheDir = Path.Combine(baseDir, "Cache");
        _versionFile = Path.Combine(baseDir, "version.json");
        _configFile = Path.Combine(baseDir, "config.json");

        Directory.CreateDirectory(_cacheDir);

        LoadConfiguration();
        LoadLocalVersion();
    }

    private void LoadConfiguration()
    {
        try
        {
            // Check local directory first (portable/dev friendly)
            var localConfig = Path.Combine(AppContext.BaseDirectory, "config.json");
            if (File.Exists(localConfig))
            {
                _configFile = localConfig; // Use this as source
            }

            if (File.Exists(_configFile))
            {
                var json = File.ReadAllText(_configFile);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("RepoOwner", out var owner)) _repoOwner = owner.GetString() ?? _repoOwner;
                if (doc.RootElement.TryGetProperty("RepoName", out var name)) _repoName = name.GetString() ?? _repoName;
            }
            else
            {
                // Create default config in AppData if neither exists
                var options = new JsonSerializerOptions { WriteIndented = true };
                var json = JsonSerializer.Serialize(new { RepoOwner = _repoOwner, RepoName = _repoName }, options);
                File.WriteAllText(_configFile, json);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[OptiscalerMgmt] Config load error, using defaults: {ex.Message}");
        }
    }

    private void LoadLocalVersion()
    {
        if (File.Exists(_versionFile))
        {
            try
            {
                var json = File.ReadAllText(_versionFile);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("version", out var v))
                {
                    CurrentLocalVersion = v.GetString();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[OptiscalerMgmt] Corrupt version file: {ex.Message}");
            }
        }
    }

    public Exception? LastError { get; private set; }

    public async Task CheckForUpdatesAsync()
    {
        LastError = null;
        try
        {
            // GitHub API Release (Latest Stable)
            var url = $"https://api.github.com/repos/{_repoOwner}/{_repoName}/releases/latest";
            var release = await _httpClient.GetFromJsonAsync<GitHubRelease>(url);

            if (release != null)
            {
                LatestRemoteVersion = release.tag_name;

                IsUpdateAvailable = string.IsNullOrEmpty(CurrentLocalVersion) ||
                    VersionComparer.Instance.Compare(CurrentLocalVersion, LatestRemoteVersion) < 0;

                OnStatusChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            LastError = ex;
            Console.WriteLine($"[OptiScaler Update ERROR] Check failed: {ex}");
        }
    }

    public async Task DownloadAndExtractUpdateAsync()
    {
        if (string.IsNullOrEmpty(LatestRemoteVersion)) await CheckForUpdatesAsync();
        if (string.IsNullOrEmpty(LatestRemoteVersion)) throw new Exception("Could not verify latest version.");

        // Fetch release asset again from list
        var url = $"https://api.github.com/repos/{_repoOwner}/{_repoName}/releases?per_page=1";
        var releases = await _httpClient.GetFromJsonAsync<GitHubRelease[]>(url);

        if (releases == null || releases.Length == 0) throw new Exception("No releases found.");
        var release = releases[0];

        if (release.assets == null || release.assets.Length == 0)
            throw new Exception("No assets found in release.");

        // Find the archive file (.7z preferred, then .zip)
        var asset = release.assets.FirstOrDefault(a => a.name != null && a.name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase));
        if (asset == null) asset = release.assets.FirstOrDefault(a => a.name != null && a.name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
        if (asset == null) asset = release.assets[0]; // Fallback

        // asset.name comes from the GitHub API — strip any directory components before using it
        // as a file name so a malicious release entry cannot redirect the download target.
        var archiveName = SafePath.SanitizeSegment(Path.GetFileName(asset.name ?? "update.zip"));
        if (string.IsNullOrWhiteSpace(archiveName)) archiveName = "update.zip";
        var archivePath = Path.Combine(Path.GetTempPath(), $"OptiScalerLegacy_{Guid.NewGuid()}_{archiveName}");

        if (string.IsNullOrWhiteSpace(asset.browser_download_url))
            throw new Exception("The release asset has no download URL.");

        try
        {
            // Stream with the shared helper: a failed attempt never publishes a truncated archive.
            await HttpRetryHelper.DownloadToFileAsync(
                () => _httpClient, asset.browser_download_url, archivePath,
                maxRetries: 2, timeoutSeconds: 300);

            // Verify GitHub's published digest when present before touching the cache.
            if (!string.IsNullOrEmpty(asset.digest) &&
                asset.digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                var expectedHash = asset.digest["sha256:".Length..];
                var check = DownloadIntegrity.VerifyHash(archivePath, expectedHash);
                if (!check.IsValid)
                    throw new Exception("Downloaded update failed integrity verification.");
            }

            // Extract into a staging directory first: a failed/corrupt archive must not wipe the
            // existing cache, and only a fully validated extraction replaces it.
            var stagingDir = Path.Combine(Path.GetTempPath(), $"OptiScalerLegacy_stage_{Guid.NewGuid():N}");
            Directory.CreateDirectory(stagingDir);
            try
            {
                const int maxEntries = 10000;
                const long maxTotalBytes = 1024L * 1024 * 1024;
                int entryCount = 0;
                long totalBytes = 0;

                // Extract with path traversal validation
                try
                {
                    using (var archive = ArchiveFactory.OpenArchive(archivePath))
                    {
                        foreach (var entry in archive.Entries)
                        {
                            if (entry.IsDirectory) continue;

                            if (++entryCount > maxEntries)
                                throw new Exception("Archive contains too many entries.");
                            var entryKey = entry.Key ?? string.Empty;
                            // Rejects absolute paths, ".." traversal, Windows separators and
                            // case-variant siblings on case-sensitive filesystems.
                            var fullDest = SafeArchivePath.Resolve(stagingDir, entryKey);
                            var destDir = Path.GetDirectoryName(fullDest);
                            if (destDir != null) Directory.CreateDirectory(destDir);
                            using var entryStream = entry.OpenEntryStream();
                            using var fileStream = File.Create(fullDest);
                            var buffer = new byte[81920];
                            int read;
                            while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                totalBytes += read;
                                if (totalBytes > maxTotalBytes)
                                    throw new Exception("Archive expands beyond the allowed size.");
                                fileStream.Write(buffer, 0, read);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    throw new Exception($"Extraction failed: {ex.Message}");
                }

                // Swap the validated staging tree into the cache.
                if (Directory.Exists(_cacheDir))
                {
                    foreach (var file in Directory.GetFiles(_cacheDir))
                    {
                        try { File.Delete(file); } catch { }
                    }
                    foreach (var dir in Directory.GetDirectories(_cacheDir))
                    {
                        try { Directory.Delete(dir, true); } catch { }
                    }
                }
                else
                {
                    Directory.CreateDirectory(_cacheDir);
                }
                foreach (var dir in Directory.GetDirectories(stagingDir))
                    Directory.Move(dir, Path.Combine(_cacheDir, Path.GetFileName(dir)));
                foreach (var file in Directory.GetFiles(stagingDir))
                    File.Move(file, Path.Combine(_cacheDir, Path.GetFileName(file)), overwrite: true);
            }
            finally
            {
                try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch { }
            }
        }
        finally
        {
            try { if (File.Exists(archivePath)) File.Delete(archivePath); } catch { }
        }

        // Update stored version
        CurrentLocalVersion = LatestRemoteVersion;
        IsUpdateAvailable = false;

        var json = JsonSerializer.Serialize(new { version = CurrentLocalVersion });
        await File.WriteAllTextAsync(_versionFile, json);

        OnStatusChanged?.Invoke();
    }

    public string GetCacheDirectory()
    {
        return _cacheDir;
    }

    // DTOs
    private class GitHubRelease
    {
        public string? tag_name { get; set; }
        public GitHubAsset[]? assets { get; set; }
    }

    private class GitHubAsset
    {
        public string? name { get; set; }
        public string? browser_download_url { get; set; }
        public string? digest { get; set; }
    }
}
