namespace VR.WolverineTool.Models.Storage
{
    /// <summary>
    /// &lt;data&gt;\session.json, written right before the app restarts itself (reconnect) and read once on the next start:
    /// window placement, selected profile, editor scroll, log panel and unsaved edits (as a draft).
    /// </summary>
    public record SessionState(
        DateTime SavedAt,
        double Left,
        double Top,
        double Width,
        double Height,
        bool Maximized,
        string? Selected,
        double Scroll,
        bool LogOpen,
        Profile? Draft);
}