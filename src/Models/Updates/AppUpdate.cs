namespace VR.WolverineTool.Models.Updates
{
    /// <summary>A newer release of this app on GitHub.</summary>
    public record AppUpdate(Version Version, string Notes, Uri Page, Uri Setup, string Sha256);
}
