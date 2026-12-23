namespace VR.WolverineTool.Models.Enums
{
    /// <summary>What the status line in the main window shows.</summary>
    public enum ConnectionState
    {
        Starting,
        Waiting,
        Checking,
        Healthy,
        Bad,
        Disconnected,
        Absent,
    }
}