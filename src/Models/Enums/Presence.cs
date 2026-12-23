namespace VR.WolverineTool.Models.Enums
{
    /// <summary>What Windows (Plug and Play) knows about the controller.</summary>
    public enum Presence
    {
        /// <summary>No cable / dongle: Windows doesn't see the controller at all.</summary>
        Absent,

        /// <summary>Cable / dongle connected, but the controller doesn't answer (turned off or still waking up).</summary>
        Off,

        /// <summary>The controller answers (Windows created its Xbox game-controller child device).</summary>
        On,
    }
}