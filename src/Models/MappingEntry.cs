namespace WolverineTool.Models
{
    public class MappingEntry : Observable
    {
        private string target = Catalog.NoMapping;

        /// <summary>M1..M6.</summary>
        public string Button { get; init; } = string.Empty;

        public string Target
        {
            get => this.target;
            set => this.Set(ref this.target, value);
        }
    }
}