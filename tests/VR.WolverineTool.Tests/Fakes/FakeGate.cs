using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Tests.Fakes
{
    /// <summary>The app's place in front, switched by the test.</summary>
    public class FakeGate : IForegroundGate
    {
        private volatile bool isOpen = true;

        public bool IsOpen
        {
            get => this.isOpen;
            set => this.isOpen = value;
        }
    }
}
