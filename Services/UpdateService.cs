using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace BotManager.Services;

public sealed record UpdateCheckResult(
    bool HasUpdate,
    string CurrentVersion,
    string LatestVersion,
    string? DownloadUrl,
    string? ReleaseNotes,
    string? ErrorMessage = null);

public static class UpdateService
{
    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BotManager", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public const string DefaultRepoSlug = "anhtrut/TS-Bot-Manager";

    public static string RepoConfigFile => Path.Combine(AppContext.BaseDirectory, "botmanager.repo.txt");

    public static string GetCurrentVersionTag()
    {
        var asm = Assembly.GetExecutingAssembly();
        var infoVer = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(infoVer))
        {
            string clean = infoVer.Split('+')[0].Trim();
            return clean.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? clean : $"v{clean}";
        }

        var ver = asm.GetName().Version;
        if (ver is not null)
            return $"v{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";

        return "v1.0.1";
    }

    public static string? LoadSavedRepo()
    {
        try
        {
            if (File.Exists(RepoConfigFile))
            {
                string raw = File.ReadAllText(RepoConfigFile).Trim();
                string? saved = NormalizeRepoSlug(raw);
                if (!string.IsNullOrEmpty(saved))
                    return saved;
            }
        }
        catch
        {
            // Bỏ qua lỗi đọc file repo
        }

        return DefaultRepoSlug;
    }

    public static void SaveRepo(string ownerRepo)
    {
        string? normalized = NormalizeRepoSlug(ownerRepo);
        if (!string.IsNullOrEmpty(normalized))
            File.WriteAllText(RepoConfigFile, normalized);
    }

    public static string? NormalizeRepoSlug(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        string s = input.Trim().Trim('/');
        if (s.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            s = s["https://github.com/".Length..];
        else if (s.StartsWith("http://github.com/", StringComparison.OrdinalIgnoreCase))
            s = s["http://github.com/".Length..];

        if (s.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            s = s[..^4];

        var parts = s.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $"{parts[0]}/{parts[1]}" : null;
    }

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(string ownerRepo, CancellationToken ct = default)
    {
        string current = GetCurrentVersionTag();
        try
        {
            string url = $"https://api.github.com/repos/{ownerRepo}/releases/latest";
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(false, current, current, null, null,
                    $"GitHub trả về mã lỗi {(int)resp.StatusCode} ({resp.ReasonPhrase}).");
            }

            using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            var root = doc.RootElement;

            string latestTag = root.TryGetProperty("tag_name", out var tagEl)
                ? tagEl.GetString() ?? current
                : current;

            string? notes = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() : null;
            string? zipUrl = null;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string? name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() : null;
                    string? dl = asset.TryGetProperty("browser_download_url", out var dEl) ? dEl.GetString() : null;
                    if (!string.IsNullOrEmpty(name) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(dl))
                    {
                        zipUrl = dl;
                        break;
                    }
                }
            }

            bool hasNewer = IsNewerVersion(latestTag, current);
            return new UpdateCheckResult(hasNewer, current, latestTag, zipUrl, notes);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, current, current, null, null, ex.Message);
        }
    }

    public static async Task DownloadAndApplyUpdateAsync(string downloadUrl, CancellationToken ct = default)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "BotManager_Update_" + Guid.NewGuid().ToString("N")[..8]);
        string zipPath = Path.Combine(tempRoot, "update.zip");
        string extractDir = Path.Combine(tempRoot, "extracted");
        Directory.CreateDirectory(extractDir);

        using (var resp = await Http.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var fs = File.Create(zipPath);
            await resp.Content.CopyToAsync(fs, ct);
        }

        ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

        string targetDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string exePath = Path.Combine(targetDir, "BotManager.exe");
        int currentPid = Environment.ProcessId;

        string batPath = Path.Combine(tempRoot, "apply_update.bat");
        string batContent = $"""
            @echo off
            chcp 65001 >nul
            :waitloop
            tasklist /FI "PID eq {currentPid}" 2>NUL | find /I "{currentPid}" >NUL
            if not errorlevel 1 (
                timeout /t 1 /nobreak >NUL
                goto waitloop
            )
            xcopy /Y /E /I "{extractDir}\*" "{targetDir}\" >NUL
            start "" "{exePath}"
            rmdir /S /Q "{tempRoot}"
            """;

        await File.WriteAllTextAsync(batPath, batContent, ct);

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"\"{batPath}\"\"",
            CreateNoWindow = true,
            UseShellExecute = false
        });
    }

    private static bool IsNewerVersion(string latestTag, string currentTag)
    {
        if (TryParseVersion(latestTag, out var latest) && TryParseVersion(currentTag, out var current))
            return latest > current;

        return !string.Equals(latestTag.Trim(), currentTag.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseVersion(string raw, out Version version)
    {
        string clean = raw.Trim().TrimStart('v', 'V').Split('-')[0];
        return Version.TryParse(clean, out version!);
    }
}
