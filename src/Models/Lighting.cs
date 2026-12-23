namespace VR.WolverineTool.Models
{
    public class Lighting : Observable
    {
        /// <summary>Effect could not be read (the slot was not the active one).</summary>
        public const string Unknown = "?";

        private string effect = "static";
        private int staticMode;
        private int staticIndex;
        private int speed;
        private int brightness = 25;

        /// <summary>"static", "spectrum", "none" or <see cref="Unknown"/>.</summary>
        public string Effect
        {
            get => this.effect;
            set => this.Set(ref this.effect, value);
        }

        /// <summary>0 = preset palette, 1 = custom colors.</summary>
        public int StaticMode
        {
            get => this.staticMode;
            set => this.Set(ref this.staticMode, value);
        }

        public int StaticIndex
        {
            get => this.staticIndex;
            set => this.Set(ref this.staticIndex, Math.Clamp(value, 0, 15));
        }

        public int Speed
        {
            get => this.speed;
            set => this.Set(ref this.speed, value);
        }

        public int Brightness
        {
            get => this.brightness;
            set => this.Set(ref this.brightness, Math.Clamp(value, 0, 100));
        }
    }
}