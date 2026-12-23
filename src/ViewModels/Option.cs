namespace VR.WolverineTool.ViewModels
{
    public class Option : OptionBase<string>
    {
        public Option(string key, Func<string> label)
            : base(key, label)
        {
        }

        /// <summary>A label that is the same in every language (e.g. "English").</summary>
        public Option(string key, string fixedLabel)
            : base(key, () => fixedLabel)
        {
        }
    }
}