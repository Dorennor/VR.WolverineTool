using System.Text.Encodings.Web;
using System.Text.Json;

namespace VR.WolverineTool.Helpers
{
    /// <summary>JSON settings for every file the app writes: indented, camelCase, non-ASCII kept readable.</summary>
    public static class JsonDefaults
    {
        public static readonly JsonSerializerOptions Options = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
    }
}