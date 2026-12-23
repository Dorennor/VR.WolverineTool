using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace VR.WolverineTool.Models
{
    /// <summary>Property change notifications plus <see cref="Changed"/>, which drives "unsaved changes".</summary>
    public abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>Fires on any property change made through <see cref="Set"/>.</summary>
        [JsonIgnore]
        public Action? Changed { get; set; }

        protected void Raise([CallerMemberName] string? name = null)
        {
            this.PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;

            field = value;
            this.Raise(name);
            this.Changed?.Invoke();

            return true;
        }
    }
}