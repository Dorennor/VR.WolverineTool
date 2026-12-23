namespace VR.WolverineTool.Interfaces
{
    public interface IThemeService
    {
        /// <summary>"system", "light" or "dark".</summary>
        void Apply(string theme);
    }
}