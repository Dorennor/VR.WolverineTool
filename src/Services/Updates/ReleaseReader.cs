using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

using VR.WolverineTool.Models.Updates;

namespace VR.WolverineTool.Services.Updates
{
    /// <summary>Reads GitHub's description of a release.</summary>
    internal static partial class ReleaseReader
    {
        private const string Sha256Prefix = "sha256:";

        /// <param name="downloads">Where the installer has to come from.</param>
        /// <exception cref="IOException">No version, or no installer with a checksum.</exception>
        public static AppUpdate Read(ReadOnlyMemory<byte> json, string downloads)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                var release = document.RootElement;
                var tag = GetText(release, "tag_name");

                if (!Version.TryParse(tag.TrimStart('v'), out var version))
                    throw new IOException($"\"{tag}\" is not a version.");

                var name = $"WolverineToolSetup-{version}.exe";

                foreach (var asset in release.GetProperty("assets").EnumerateArray())
                {
                    var address = GetText(asset, "browser_download_url");
                    var digest = GetText(asset, "digest");

                    if (GetText(asset, "name") == name && address.StartsWith(downloads, StringComparison.OrdinalIgnoreCase) && digest.StartsWith(Sha256Prefix, StringComparison.Ordinal))
                        return new(version, ToPlainText(GetText(release, "body")), new(GetText(release, "html_url")), new(address), digest[Sha256Prefix.Length..]);
                }

                throw new IOException($"The release {tag} has no {name} with a checksum.");
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or UriFormatException)
            {
                throw new IOException("The answer is not a release.", ex);
            }
        }

        private static string GetText(JsonElement element, string name)
        {
            if (element.TryGetProperty(name, out var value))
                return value.GetString() ?? string.Empty;

            return string.Empty;
        }

        private static string ToPlainText(string markdown)
        {
            var text = Link().Replace(markdown, "$1");

            return text.Replace("**", string.Empty, StringComparison.Ordinal).Replace("`", string.Empty, StringComparison.Ordinal).Trim();
        }

        [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
        private static partial Regex Link();
    }
}
