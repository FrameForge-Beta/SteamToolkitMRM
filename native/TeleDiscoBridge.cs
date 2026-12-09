using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteamToolkitMRM;

internal sealed class TeleDiscoDiscovery
{
    [JsonPropertyName("installed")]
    public bool Installed { get; set; }

    [JsonPropertyName("running")]
    public bool Running { get; set; }

    [JsonPropertyName("port")]
    public int Port { get; set; }

    [JsonPropertyName("token")]
    public string? Token { get; set; }

    [JsonPropertyName("githubUrl")]
    public string? GithubUrl { get; set; }
}

internal static class TeleDiscoBridge
{
    public const string DefaultGithubUrl = "https://github.com/FrameForge-Beta/TeleDisco-MRM";

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(30)
    };

    private static readonly HttpClient QuickHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(4)
    };

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static string BridgeFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TeleDisco MRM",
        "bridge.json");

    public static bool IsTeleDiscoInstalled()
    {
        if (File.Exists(BridgeFilePath))
            return true;

        string exePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "TeleDisco MRM",
            "TeleDisco MRM.exe");
        return File.Exists(exePath);
    }

    public static TeleDiscoDiscovery? ReadDiscovery()
    {
        try
        {
            if (!File.Exists(BridgeFilePath))
                return null;
            string json = File.ReadAllText(BridgeFilePath);
            return JsonSerializer.Deserialize<TeleDiscoDiscovery>(json, JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    public static string GetGithubUrl()
    {
        var d = ReadDiscovery();
        return !string.IsNullOrWhiteSpace(d?.GithubUrl) ? d.GithubUrl! : DefaultGithubUrl;
    }

    public static async Task<(bool Online, bool Connected, string? User)> CheckStatusAsync(CancellationToken ct = default)
    {
        var d = ReadDiscovery();
        if (d is null || !d.Running || d.Port <= 0 || string.IsNullOrWhiteSpace(d.Token))
            return (false, false, null);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{d.Port}/api/bridge/status");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", d.Token);
            using var res = await QuickHttp.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
                return (false, false, null);
            string body = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            bool connected = doc.RootElement.TryGetProperty("connected", out var c) && c.GetBoolean();
            string? user = doc.RootElement.TryGetProperty("user", out var u) ? u.GetString() : null;
            return (true, connected, user);
        }
        catch
        {
            return (false, false, null);
        }
    }

    public static async Task<HashSet<string>?> ListRemoteBackupsAsync(string remoteDir, CancellationToken ct = default)
    {
        var d = ReadDiscovery();
        if (d is null || !d.Running || d.Port <= 0 || string.IsNullOrWhiteSpace(d.Token))
            return null;

        try
        {
            string dir = string.IsNullOrWhiteSpace(remoteDir) ? "/SteamBackups" : remoteDir.Trim();
            string url = $"http://127.0.0.1:{d.Port}/api/bridge/list?remoteDir={Uri.EscapeDataString(dir)}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", d.Token);
            using var res = await QuickHttp.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
                return null;
            string body = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (doc.RootElement.TryGetProperty("items", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in arr.EnumerateArray())
                {
                    string? s = el.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) set.Add(s);
                }
            }
            return set;
        }
        catch
        {
            return null;
        }
    }

    public static async Task<(bool Ok, bool Skipped)> UploadBackupAsync(
        string localPath,
        string? metaPath,
        string remoteDir,
        string backupName,
        bool pinned,
        bool deleteLocalAfter,
        bool skipIfExists = false,
        CancellationToken ct = default)
    {
        var d = ReadDiscovery();
        if (d is null || !d.Running || d.Port <= 0 || string.IsNullOrWhiteSpace(d.Token))
            return (false, false);

        try
        {
            var payload = new
            {
                localPath,
                metaPath,
                remoteDir = string.IsNullOrWhiteSpace(remoteDir) ? "/SteamBackups" : remoteDir.Trim(),
                backupName,
                pinned,
                deleteLocalAfter,
                skipIfExists
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{d.Port}/api/bridge/upload")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", d.Token);
            using var res = await Http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
                return (false, false);
            string body = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            bool skipped = doc.RootElement.TryGetProperty("skipped", out var sk) && sk.GetBoolean();
            return (true, skipped);
        }
        catch
        {
            return (false, false);
        }
    }

    public static async Task SyncPinAsync(string remoteDir, string backupName, bool pinned, CancellationToken ct = default)
    {
        var d = ReadDiscovery();
        if (d is null || !d.Running || d.Port <= 0 || string.IsNullOrWhiteSpace(d.Token))
            return;

        try
        {
            var payload = new
            {
                remoteDir = string.IsNullOrWhiteSpace(remoteDir) ? "/SteamBackups" : remoteDir.Trim(),
                backupName,
                pinned
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{d.Port}/api/bridge/pin")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", d.Token);
            using var _ = await QuickHttp.SendAsync(req, ct);
        }
        catch { }
    }

    public static async Task NotifyCleanupAsync(string remoteDir, string backupName, CancellationToken ct = default)
    {
        var d = ReadDiscovery();
        if (d is null || !d.Running || d.Port <= 0 || string.IsNullOrWhiteSpace(d.Token))
            return;

        try
        {
            var payload = new
            {
                remoteDir = string.IsNullOrWhiteSpace(remoteDir) ? "/SteamBackups" : remoteDir.Trim(),
                backupName
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{d.Port}/api/bridge/cleanup")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", d.Token);
            using var _ = await QuickHttp.SendAsync(req, ct);
        }
        catch { }
    }
}
