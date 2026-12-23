namespace VR.WolverineTool.Tools.GipProbe
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] arguments)
        {
            Application.EnableVisualStyles();
            Application.Run(new ProbeWindow(arguments));
        }
    }
}
