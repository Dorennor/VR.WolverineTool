using System.Reflection;

namespace VR.WolverineTool.Helpers
{
    public static class AppVersion
    {
        /// <summary>Major, minor, build: what releases are named after.</summary>
        public static Version Current
        {
            get
            {
                var version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

                return new Version(version.Major, version.Minor, version.Build);
            }
        }
    }
}
