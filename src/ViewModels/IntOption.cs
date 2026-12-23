namespace VR.WolverineTool.ViewModels
{
    public class IntOption : OptionBase<int>
    {
        public IntOption(int key, Func<string> label)
            : base(key, label)
        {
        }
    }
}