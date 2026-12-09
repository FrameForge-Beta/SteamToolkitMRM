using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace SteamToolkitMRM;

internal sealed record UpdateCheckResult(
    bool HasUpdate,
    string CurrentVersion,
    string LatestTag,
    string ReleaseUrl,
    string? SetupUrl,
    bool IsPortable);

internal static class AutoUpdater
{
    private const string Repo = "FrameForge-Beta/SteamToolkitMRM";
    private const string LatestApiUrl = $"https://api.github.com/repos/{Repo}/releases/latest";

    private static readonly HttpClient ApiHttp = CreateClient(TimeSpan.FromSeconds(15));
    private static readonly HttpClient DownloadHttp = CreateClient(TimeSpan.FromMinutes(10));

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var c = new HttpClient { Timeout = timeout };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("SteamToolkitMRM-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static string CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "6.1.0" : $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
        }
    }

    public static bool IsInstalledBuild() =>
        File.Exists(Path.Combine(AppContext.BaseDirectory, "steamtoolkit-installed.flag"));

    private static int[] ParseVersion(string raw)
    {
        string cleaned = new string(raw.SkipWhile(ch => !char.IsDigit(ch)).ToArray());
        if (string.IsNullOrWhiteSpace(cleaned)) return [0, 0, 0];
        return cleaned.Split('.', '-', '_')
            .Select(s => int.TryParse(s, out int n) ? n : 0)
            .Take(3)
            .ToArray();
    }

    public static bool IsNewer(string remoteTag, string currentVersion)
    {
        int[] r = ParseVersion(remoteTag);
        int[] c = ParseVersion(currentVersion);
        for (int i = 0; i < 3; i++)
        {
            int rv = i < r.Length ? r[i] : 0;
            int cv = i < c.Length ? c[i] : 0;
            if (rv > cv) return true;
            if (rv < cv) return false;
        }
        return false;
    }

    public static async Task<UpdateCheckResult> CheckAsync(CancellationToken ct = default)
    {
        string current = CurrentVersion;
        bool isPortable = !IsInstalledBuild();
        using var res = await ApiHttp.GetAsync(LatestApiUrl, ct);
        res.EnsureSuccessStatusCode();
        string body = await res.Content.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        string tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "") : "";
        string htmlUrl = root.TryGetProperty("html_url", out var u)
            ? (u.GetString() ?? $"https://github.com/{Repo}/releases/latest")
            : $"https://github.com/{Repo}/releases/latest";

        if (string.IsNullOrWhiteSpace(tag) || !IsNewer(tag, current))
            return new UpdateCheckResult(false, current, tag, htmlUrl, null, isPortable);

        string? setupUrl = null;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out var n) ? (n.GetString() ?? "") : "";
                if (name.EndsWith("Setup.exe", StringComparison.OrdinalIgnoreCase) &&
                    asset.TryGetProperty("browser_download_url", out var dl))
                {
                    setupUrl = dl.GetString();
                    break;
                }
            }
        }

        return new UpdateCheckResult(true, current, tag, htmlUrl, setupUrl, isPortable);
    }

    public static async Task<bool> DownloadAndLaunchInstallerAsync(UpdateCheckResult info, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(info.SetupUrl))
            return false;

        string safeTag = new string(info.LatestTag.Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_' ? ch : '_').ToArray());
        string dest = Path.Combine(Path.GetTempPath(), $"SteamToolkitMRM-Update-{safeTag}.exe");
        string tmp = dest + ".part";

        using (var res = await DownloadHttp.GetAsync(info.SetupUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            res.EnsureSuccessStatusCode();
            await using var src = await res.Content.ReadAsStreamAsync(ct);
            await using var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None);
            await src.CopyToAsync(fs, ct);
        }

        File.Move(tmp, dest, overwrite: true);
        Process.Start(new ProcessStartInfo
        {
            FileName = dest,
            Arguments = "/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
            UseShellExecute = true
        });
        return true;
    }
}
