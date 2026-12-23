using System.Net.Http;
using System.Text.Json;

using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Device;

namespace VR.WolverineTool.Services
{
    public class FirmwareUpdateService : IFirmwareUpdateService
    {
        /// <summary>
        /// The general firmware page is a_id 14587. The updater file URL itself contains its MD5, so it can't be predicted.
        /// </summary>
        private const string UpdaterPageUrl = "https://mysupport.razer.com/app/answers/detail/a_id/14630";

        private static readonly string[] BaseUrls =
        [
            "https://synapse-x-assets.razerzone.com/A3F",
            "https://synapse-x-assets.s3.dualstack.us-east-1.amazonaws.com/A3F",
            "https://synapse-x-assets.s3.us-east-1.amazonaws.com/A3F",
        ];

        private readonly IAppLog log;

        public FirmwareUpdateService(IAppLog log)
        {
            this.log = log;
        }

        public string UpdaterPage => UpdaterPageUrl;

        public async Task<LatestFirmware?> FetchAsync()
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("WolverineTool");

            var controller = await this.FetchVersionAsync(http, "fw");
            var radio = await this.FetchVersionAsync(http, "rf");
            var dongle = await this.FetchVersionAsync(http, "dock");

            if (controller.Length == 0 && radio.Length == 0 && dongle.Length == 0)
                return null;

            return new LatestFirmware(controller, radio, dongle);
        }

        /// <summary>The version from the first mirror that answers; empty when none does.</summary>
        private async Task<string> FetchVersionAsync(HttpClient http, string component)
        {
            foreach (var baseUrl in BaseUrls)
            {
                try
                {
                    var json = await http.GetStringAsync($"{baseUrl}/{component}/manifest.json");
                    using var document = JsonDocument.Parse(json);
                    var version = document.RootElement.GetProperty("version").GetString() ?? string.Empty;

                    return version.TrimStart('v', 'V');
                }
                catch (Exception ex)
                {
                    this.log.Write($"firmware check: {component} via {baseUrl} failed: {ex.Message}");
                }
            }

            return string.Empty;
        }
    }
}