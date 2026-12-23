namespace VR.WolverineTool.Interfaces
{
    /// <summary>In Xbox mode Windows passes the controller's replies on only to the process that owns the foreground window.</summary>
    public interface IForegroundGate
    {
        bool IsOpen { get; }
    }
}
