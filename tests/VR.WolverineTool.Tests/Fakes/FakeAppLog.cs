using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Tests.Fakes
{
    /// <summary>Collects the written lines instead of writing a file.</summary>
    public class FakeAppLog : IAppLog
    {
        public event Action<string>? Line;

        public List<string> Lines { get; } = [];

        public bool Verbose { get; set; }

        public void Start()
        {
        }

        public void Write(string message)
        {
            this.Lines.Add(message);
            this.Line?.Invoke(message);
        }

        public void ApplyRetention()
        {
        }
    }
}