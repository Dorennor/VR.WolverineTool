using System.IO;

using WolverineTool.Models.Settings;
using WolverineTool.Services;
using WolverineTool.Tests.Fakes;

namespace WolverineTool.Tests.Helpers
{
    /// <summary>A temporary data folder with the real settings and path services pointed at it.</summary>
    public class TestEnvironment : IDisposable
    {
        private bool disposed;

        public TestEnvironment()
        {
            this.Root = Path.Combine(Path.GetTempPath(), "WolverineToolTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(this.Root);
            this.Locations = new AppLocations(Path.Combine(this.Root, "data"), Path.Combine(this.Root, "project"));
            this.Settings = new SettingsService(this.Locations);
            this.Paths = new AppPaths(this.Locations, this.Settings);
        }

        public string Root { get; }

        public AppLocations Locations { get; }

        public SettingsService Settings { get; }

        public AppPaths Paths { get; }

        public FakeAppLog Log { get; } = new();

        public void Dispose()
        {
            this.Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (this.disposed)
                return;

            if (disposing && Directory.Exists(this.Root))
                Directory.Delete(this.Root, true);

            this.disposed = true;
        }
    }
}