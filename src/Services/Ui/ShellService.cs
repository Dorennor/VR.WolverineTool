using System.Diagnostics;
using System.IO;

using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Services.Ui
{
    public class ShellService : IShellService
    {
        private readonly IAppLog log;

        public ShellService(IAppLog log)
        {
            this.log = log;
        }

        public void OpenFolder(string path)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                this.log.Write($"can't open {path}: {ex.Message}");
            }
        }

        public void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                this.log.Write("can't open the browser: " + ex.Message);
            }
        }
    }
}