namespace WolverineTool.Interfaces
{
    /// <summary>Where the app keeps its files; the data and backup folders follow the settings.</summary>
    public interface IAppPaths
    {
        /// <summary>Documents\Wolverine Tool (follows Documents folder redirection).</summary>
        string DefaultDataDir { get; }

        string ConfigFile { get; }

        string LegacyProjectRoot { get; }

        string DataDir { get; }

        string ProfilesDir { get; }

        string LogsDir { get; }

        string DefaultBackupDir { get; }

        string BackupDir { get; }

        string SessionFile { get; }

        /// <summary>Counter of automatic reconnects in a row (survives the restart).</summary>
        string AutoReconnectFile { get; }
    }
}