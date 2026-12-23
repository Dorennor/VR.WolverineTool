using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Tools.GipProbe
{
    /// <summary>Verbose log to gip-probe.log next to the exe (rewritten on every run).</summary>
    public class ProbeLog : IAppLog
    {
        private readonly Lock gate = new();
        private readonly string path = Path.Combine(AppContext.BaseDirectory, "gip-probe.log");

        public event Action<string>? Line;

        public bool Verbose => true;

        public void Start()
        {
            File.Delete(this.path);
        }

        public void Write(string message)
        {
            var line = $"{DateTime.Now:HH:mm:ss.fff} {message}";

            lock (this.gate)
                File.AppendAllText(this.path, line + Environment.NewLine);

            this.Line?.Invoke(line);
        }

        public void ApplyRetention()
        {
        }
    }
}
