using System.Net.Http;
using System.Text.Json;

namespace WolverineTool.Services;

/// <summary>
/// Asks Razer's public firmware manifests (the same ones Razer's app uses) for the latest versions.
/// Check only — flashing is left to Razer's official updater (a failed flash can brick the controller).
/// </summary>
public static class FirmwareUpdates
{
    /// <summary>
    /// Razer's support page with the official V3 Pro firmware updater download (the general
    /// firmware page is a_id 14587). The file URL itself contains its MD5, so it can't be predicted.
    /// </summary>
    public const string UpdaterPage = "https://mysupport.razer.com/app/answers/detail/a_id/14630";

    private static readonly string[] BaseUrls =
    [
        "https://synapse-x-assets.razerzone.com/A3F",
        "https://synapse-x-assets.s3.dualstack.us-east-1.amazonaws.com/A3F",
        "https://synapse-x-assets.s3.us-east-1.amazonaws.com/A3F",
    ];

    public sealed record Latest(string Controller, string Radio, string Dongle);

    public static async Task<Latest?> FetchAsync(Action<string> log)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WolverineTool");

        async Task<string> One(string component)
        {
            foreach (var b in BaseUrls)
            {
                try
                {
                    var json = await http.GetStringAsync($"{b}/{component}/manifest.json");
                    using var doc = JsonDocument.Parse(json);
                    var v = doc.RootElement.GetProperty("version").GetString() ?? "";
                    return v.TrimStart('v', 'V');
                }
                catch (Exception ex) { log($"firmware check: {component} via {b} failed: {ex.Message}"); }
            }
            return "";
        }

        var fw = await One("fw");
        var rf = await One("rf");
        var dock = await One("dock");
        return fw == "" && rf == "" && dock == "" ? null : new Latest(fw, rf, dock);
    }

    /// <summary>True if <paramref name="latest"/> is a newer version than <paramref name="installed"/>.</summary>
    public static bool IsNewer(string latest, string installed) =>
        Version.TryParse(latest, out var l) && Version.TryParse(installed, out var i) && i > new Version(0, 0) && l > i;
}
