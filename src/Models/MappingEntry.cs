using System.Text.Json.Serialization;

using WolverineTool.Helpers;
using WolverineTool.Localization;

namespace WolverineTool.Models
{
    /// <summary>
    /// What one extra button (M1..M6) does: an Xbox control (<see cref="Target"/>), or in PC mode a keyboard key
    /// (<see cref="Key"/>), a media key (<see cref="MediaUsage"/>) or a mouse button (<see cref="MouseButton"/>). Only one
    /// of them is in effect: the PC-mode kinds leave <see cref="Target"/> at <see cref="Catalog.NoMapping"/>.
    /// </summary>
    public class MappingEntry : Observable
    {
        /// <summary><see cref="Choice"/> for "a keyboard key" (the key itself is in <see cref="Key"/>).</summary>
        public const string KeyChoice = "KEY";

        /// <summary><see cref="Choice"/> prefix for a media key: "MEDIA:00CD".</summary>
        public const string MediaChoicePrefix = "MEDIA:";

        /// <summary><see cref="Choice"/> prefix for a mouse button: "MOUSE:1".</summary>
        public const string MouseChoicePrefix = "MOUSE:";

        private string target = Catalog.NoMapping;
        private KeyStroke? key;
        private int? mediaUsage;
        private int? mouseButton;
        private bool capturing;

        /// <summary>M1..M6.</summary>
        public string Button { get; init; } = string.Empty;

        public string Target
        {
            get => this.target;
            set
            {
                if (this.Set(ref this.target, value))
                    this.RaiseChoice();
            }
        }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public KeyStroke? Key
        {
            get => this.key;
            set
            {
                if (this.Set(ref this.key, value))
                    this.RaiseChoice();
            }
        }

        /// <summary>HID consumer usage (e.g. 0xCD = play / pause).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? MediaUsage
        {
            get => this.mediaUsage;
            set
            {
                if (this.Set(ref this.mediaUsage, value))
                    this.RaiseChoice();
            }
        }

        /// <summary>Synapse's mouse button id (see <see cref="MouseButtons"/>). Experimental.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? MouseButton
        {
            get => this.mouseButton;
            set
            {
                if (this.Set(ref this.mouseButton, value))
                    this.RaiseChoice();
            }
        }

        /// <summary>
        /// What the editor's list shows: an Xbox target, <see cref="KeyChoice"/>, "MEDIA:00CD" or "MOUSE:1". Setting it switches the
        /// kind of binding and clears the others.
        /// </summary>
        [JsonIgnore]
        public string Choice
        {
            get
            {
                if (this.Key != null)
                    return KeyChoice;

                if (this.MediaUsage is int usage)
                    return MediaChoice(usage);

                if (this.MouseButton is int mouse)
                    return MouseChoice(mouse);

                return this.Target;
            }

            set
            {
                if (value == this.Choice)
                    return;

                // All at once, so the list never sees a half-switched binding.
                this.target = Catalog.NoMapping;
                this.key = null;
                this.mediaUsage = null;
                this.mouseButton = null;

                if (value == KeyChoice)
                    this.key = KeyStroke.NotSet;
                else if (value.StartsWith(MediaChoicePrefix, StringComparison.Ordinal))
                    this.mediaUsage = Convert.ToInt32(value[MediaChoicePrefix.Length..], 16);
                else if (value.StartsWith(MouseChoicePrefix, StringComparison.Ordinal))
                    this.mouseButton = int.Parse(value[MouseChoicePrefix.Length..], System.Globalization.CultureInfo.InvariantCulture);
                else
                    this.target = value;

                this.Raise(nameof(this.Target));
                this.Raise(nameof(this.Key));
                this.Raise(nameof(this.MediaUsage));
                this.Raise(nameof(this.MouseButton));
                this.RaiseChoice();
                this.Changed?.Invoke();
            }
        }

        [JsonIgnore]
        public bool IsKey => this.Key != null;

        /// <summary>The editor is waiting for a key press for this button (not saved, not an edit).</summary>
        [JsonIgnore]
        public bool Capturing
        {
            get => this.capturing;
            set
            {
                if (this.capturing == value)
                    return;

                this.capturing = value;
                this.Raise();
                this.Raise(nameof(this.KeyText));
            }
        }

        /// <summary>Text of the editor's key button.</summary>
        [JsonIgnore]
        public string KeyText
        {
            get
            {
                if (this.Capturing)
                    return Loc.T("Ed.PressKey");

                if (this.Key is not { IsSet: true } binding)
                    return Loc.T("Ed.KeyNotSet");

                return binding.ToString();
            }
        }

        /// <summary>Keyboard, media and mouse bindings exist only in PC mode.</summary>
        [JsonIgnore]
        public bool NeedsPcMode => this.Key != null || this.MediaUsage != null || this.MouseButton != null;

        /// <summary>The binding as one comparable value, for write verification and slot comparison.</summary>
        [JsonIgnore]
        public string DeviceValue
        {
            get
            {
                if (this.Key is { IsSet: false })
                    return Loc.T("Ed.KeyNotSet");

                if (this.Key is { } binding)
                    return Loc.F("Ed.KeyValue", binding.ToString());

                if (this.MediaUsage is int usage)
                    return HidKeys.MediaName(usage);

                if (this.MouseButton is int mouse)
                    return MouseButtons.Name(mouse);

                return this.Target;
            }
        }

        public static string MediaChoice(int usage)
        {
            return MediaChoicePrefix + usage.ToString("X4");
        }

        public static string MouseChoice(int button)
        {
            return MouseChoicePrefix + button.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private void RaiseChoice()
        {
            this.Raise(nameof(this.Choice));
            this.Raise(nameof(this.IsKey));
            this.Raise(nameof(this.KeyText));
            this.Raise(nameof(this.NeedsPcMode));
        }
    }
}
