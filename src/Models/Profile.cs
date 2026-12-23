using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;

namespace VR.WolverineTool.Models
{
    /// <summary>
    /// One on-board profile: everything the controller stores per slot.
    /// This is the unit that lives in profiles\library\*.json.
    /// </summary>
    public class Profile : Observable
    {
        private string name = "New profile";
        private int clutchLeft = 5;
        private int clutchRight = 5;
        private int deadzoneLeft = 7;
        private int deadzoneRight = 7;
        private bool preventDoubleDeadzone = true;
        private string circularity = "standard";
        private bool ignoreDiagonals;
        private int vibrationLevel;
        private int sleepMinutes = 15;
        private int pollingHz = PollingRates.Global;
        private int? assignedSlot;

        public int Version { get; set; } = 1;

        public string Id { get; set; } = NewId();

        public string Name
        {
            get => this.name;
            set => this.Set(ref this.name, value);
        }

        public DateTime Modified { get; set; } = DateTime.Now;

        public string? Source { get; set; }

        /// <summary>M1..M6 -> target.</summary>
        public ObservableCollection<MappingEntry> Mapping { get; set; } = new(Catalog.ExtraButtons.Select(b => new MappingEntry { Button = b }));

        public int ClutchLeft
        {
            get => this.clutchLeft;
            set => this.Set(ref this.clutchLeft, Math.Clamp(value, 0, 10));
        }

        public int ClutchRight
        {
            get => this.clutchRight;
            set => this.Set(ref this.clutchRight, Math.Clamp(value, 0, 10));
        }

        public TriggerSettings LeftTrigger { get; set; } = new();

        public TriggerSettings RightTrigger { get; set; } = new();

        public int DeadzoneLeft
        {
            get => this.deadzoneLeft;
            set => this.Set(ref this.deadzoneLeft, Math.Clamp(value, 0, 100));
        }

        public int DeadzoneRight
        {
            get => this.deadzoneRight;
            set => this.Set(ref this.deadzoneRight, Math.Clamp(value, 0, 100));
        }

        public bool PreventDoubleDeadzone
        {
            get => this.preventDoubleDeadzone;
            set => this.Set(ref this.preventDoubleDeadzone, value);
        }

        /// <summary>"standard" or "circular".</summary>
        public string Circularity
        {
            get => this.circularity;
            set => this.Set(ref this.circularity, value);
        }

        public bool IgnoreDiagonals
        {
            get => this.ignoreDiagonals;
            set => this.Set(ref this.ignoreDiagonals, value);
        }

        /// <summary>0..6, see <see cref="Catalog.VibrationPercent"/>.</summary>
        public int VibrationLevel
        {
            get => this.vibrationLevel;
            set => this.Set(ref this.vibrationLevel, Math.Clamp(value, 0, 6));
        }

        public int SleepMinutes
        {
            get => this.sleepMinutes;
            set => this.Set(ref this.sleepMinutes, Math.Clamp(value, 0, 240));
        }

        /// <summary>
        /// Polling rate in PC mode: <see cref="PollingRates.Global"/> (default: follow the controller-wide setting), or an
        /// override of 250 Hz or 1000 Hz (1000 Hz works on the cable only). Global is never reported as a difference.
        /// </summary>
        public int PollingHz
        {
            get => this.pollingHz;
            set => this.Set(ref this.pollingHz, value);
        }

        public Lighting Lighting { get; set; } = new();

        /// <summary>UI-only: the controller slot this profile is assigned to (one profile = one slot).</summary>
        [JsonIgnore]
        public int? AssignedSlot
        {
            get => this.assignedSlot;
            set
            {
                if (this.assignedSlot == value)
                    return;

                // Raised without Changed: a slot assignment is not an edit of the profile.
                this.assignedSlot = value;
                this.Raise();
                this.Raise(nameof(this.SlotBadge));
            }
        }

        [JsonIgnore]
        public string SlotBadge
        {
            get
            {
                if (this.AssignedSlot is int slot)
                    return Loc.F("Lib.SlotBadge", slot);

                return string.Empty;
            }
        }

        public static string NewId()
        {
            return Guid.NewGuid().ToString("N")[..12];
        }

        /// <summary>What the controller accepts as a name: printable ASCII, at most <see cref="Catalog.MaxNameLength"/> characters.</summary>
        public static string Sanitize(string? name)
        {
            var printable = new string([.. (name ?? string.Empty).Where(ch => ch >= 0x20 && ch < 0x7F)]).Trim();

            if (printable.Length > Catalog.MaxNameLength)
                printable = printable[..Catalog.MaxNameLength].TrimEnd();

            return printable;
        }

        public string GetMapping(string button)
        {
            return this.Mapping.FirstOrDefault(m => m.Button == button)?.DeviceValue ?? Catalog.NoMapping;
        }

        public void RefreshTexts()
        {
            this.Raise(nameof(this.SlotBadge));
        }

        /// <summary>Wire Changed of nested objects to this profile's Changed.</summary>
        public void HookChildren()
        {
            foreach (var entry in this.Mapping)
                entry.Changed = this.ForwardChanged;

            this.LeftTrigger.Changed = this.ForwardChanged;
            this.RightTrigger.Changed = this.ForwardChanged;
            this.Lighting.Changed = this.ForwardChanged;
        }

        public Profile Clone()
        {
            var json = JsonSerializer.Serialize(this, JsonDefaults.Options);
            var copy = JsonSerializer.Deserialize<Profile>(json, JsonDefaults.Options)!;
            copy.HookChildren();

            return copy;
        }

        /// <summary>Razer's defaults for the Wolverine V3 Pro. The name stays.</summary>
        public void ResetToDefaults()
        {
            foreach (var entry in this.Mapping)
            {
                entry.Target = Catalog.NoMapping;
                entry.Key = null;
                entry.MediaUsage = null;
                entry.MouseButton = null;
            }

            this.ClutchLeft = 5;
            this.ClutchRight = 5;
            this.PollingHz = PollingRates.Global;
            this.LeftTrigger.ResetToDefaults();
            this.RightTrigger.ResetToDefaults();
            this.DeadzoneLeft = 7;
            this.DeadzoneRight = 7;
            this.PreventDoubleDeadzone = true;
            this.Circularity = "standard";
            this.IgnoreDiagonals = false;
            this.VibrationLevel = 4;
            this.SleepMinutes = 15;
            this.Lighting.Effect = "spectrum";
            this.Lighting.Brightness = 100;
            this.Lighting.Speed = 0;
            this.Lighting.StaticMode = 0;
            this.Lighting.StaticIndex = 0;
        }

        /// <summary>
        /// Compares only what is stored on the controller (used to verify a write).
        /// Returns a list of human-readable differences; empty = identical.
        /// </summary>
        public List<string> DiffOnDevice(Profile other)
        {
            var differences = new List<string>();

            foreach (var button in Catalog.ExtraButtons)
                Compare(differences, button, this.GetMapping(button), other.GetMapping(button));

            if (this.Mapping.Any(m => Catalog.UsesLeftClutch(m.Target)))
                Compare(differences, Loc.T("F.ClutchL"), this.ClutchLeft, other.ClutchLeft);

            if (this.Mapping.Any(m => Catalog.UsesRightClutch(m.Target)))
                Compare(differences, Loc.T("F.ClutchR"), this.ClutchRight, other.ClutchRight);

            CompareTrigger(differences, "LT", this.LeftTrigger, other.LeftTrigger);
            CompareTrigger(differences, "RT", this.RightTrigger, other.RightTrigger);
            Compare(differences, Loc.T("F.DzL"), this.DeadzoneLeft, other.DeadzoneLeft);
            Compare(differences, Loc.T("F.DzR"), this.DeadzoneRight, other.DeadzoneRight);
            Compare(differences, Loc.T("F.PreventDouble"), this.PreventDoubleDeadzone, other.PreventDoubleDeadzone);
            Compare(differences, Loc.T("F.Circularity"), this.Circularity, other.Circularity);
            Compare(differences, Loc.T("F.Diagonals"), this.IgnoreDiagonals, other.IgnoreDiagonals);
            Compare(differences, Loc.T("F.Vibration"), this.VibrationLevel, other.VibrationLevel);
            Compare(differences, Loc.T("F.Sleep"), this.SleepMinutes, other.SleepMinutes);

            if (this.PollingHz != PollingRates.Global && other.PollingHz != PollingRates.Global)
                Compare(differences, Loc.T("F.Polling"), this.PollingHz, other.PollingHz);

            // Effect and color can only be read for the active slot; skip them when either side is unknown.
            if (this.Lighting.Effect != Lighting.Unknown && other.Lighting.Effect != Lighting.Unknown)
            {
                Compare(differences, Loc.T("F.Effect"), this.Lighting.Effect, other.Lighting.Effect);

                if (this.Lighting.Effect == "static")
                    Compare(differences, Loc.T("F.Color"), $"{this.Lighting.StaticMode}:{this.Lighting.StaticIndex}", $"{other.Lighting.StaticMode}:{other.Lighting.StaticIndex}");
            }

            if (this.Lighting.Effect != "none" && other.Lighting.Effect != "none")
                Compare(differences, Loc.T("F.Brightness"), this.Lighting.Brightness, other.Lighting.Brightness);

            return differences;
        }

        private static void CompareTrigger(List<string> differences, string trigger, TriggerSettings mine, TriggerSettings other)
        {
            Compare(differences, Loc.F("F.TrigMode", trigger), mine.Mode, other.Mode);
            Compare(differences, Loc.F("F.TrigFrom", trigger), mine.RangeFrom, other.RangeFrom);
            Compare(differences, Loc.F("F.TrigTo", trigger), mine.RangeTo, other.RangeTo);
            Compare(differences, Loc.F("F.TrigAct", trigger), mine.ActuationPoint, other.ActuationPoint);
            Compare(differences, Loc.F("F.TrigRapid", trigger), mine.RapidTrigger, other.RapidTrigger);
        }

        private static void Compare<T>(List<string> differences, string what, T mine, T other)
        {
            if (!EqualityComparer<T>.Default.Equals(mine, other))
                differences.Add($"{what}: {mine} ≠ {other}");
        }

        private void ForwardChanged()
        {
            this.Changed?.Invoke();
        }
    }
}