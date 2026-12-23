using System.Windows;

using VR.WolverineTool.Interfaces;

namespace VR.WolverineTool.Services.Ui
{
    public class ThemeService : IThemeService
    {
        public void Apply(string theme)
        {
#pragma warning disable WPF0001 // ThemeMode is marked experimental.
            switch (theme)
            {
                case "light":
                    Application.Current.ThemeMode = ThemeMode.Light;
                    break;

                case "dark":
                    Application.Current.ThemeMode = ThemeMode.Dark;
                    break;

                default:
                    Application.Current.ThemeMode = ThemeMode.System;
                    break;
            }
#pragma warning restore WPF0001
        }
    }
}