namespace VR.WolverineTool.Interfaces
{
    public interface IShellService
    {
        /// <summary>Open the folder in Explorer, creating it first if needed.</summary>
        void OpenFolder(string path);

        /// <summary>Open a web page in the default browser; failures are logged.</summary>
        void OpenUrl(string url);
    }
}