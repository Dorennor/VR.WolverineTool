using System.Windows.Media;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.ViewModels
{
    /// <summary>One of the controller's four on-board slots: what it holds and which library profile belongs to it.</summary>
    public class SlotViewModel : Observable
    {
        private static readonly SolidColorBrush SyncedBrush = FrozenMedia.Brush(0x3F, 0xB9, 0x50);
        private static readonly SolidColorBrush DifferentBrush = FrozenMedia.Brush(0xE0, 0x9A, 0x20);
        private static readonly SolidColorBrush FailedBrush = FrozenMedia.Brush(0xE8, 0x4A, 0x4A);
        private static readonly SolidColorBrush BusyBrush = FrozenMedia.Brush(0x4C, 0x9E, 0xF0);
        private static readonly SolidColorBrush NeutralBrush = FrozenMedia.Brush(0x90, 0x90, 0x90);

        private string? deviceName;
        private Profile? deviceSettings;
        private string? assignedId;
        private SlotState state = SlotState.Unknown;
        private string detail = string.Empty;
        private bool isActive;

        public SlotViewModel()
        {
            // The slots live as long as the main window, so the subscription is never removed.
            Loc.Changed += this.OnLanguageChanged;
        }

        public int Slot { get; init; }

        /// <summary>The controller's shortcut that activates the slot.</summary>
        public string Shortcut { get; init; } = string.Empty;

        public string Header => Loc.F("Slot.Header", this.Slot);

        /// <summary>The name stored on the controller.</summary>
        public string? DeviceName
        {
            get => this.deviceName;
            set
            {
                this.Set(ref this.deviceName, value);
                this.Raise(nameof(this.DeviceNameText));
            }
        }

        public string DeviceNameText
        {
            get
            {
                if (this.DeviceName is { Length: > 0 } name)
                    return name;

                return "—";
            }
        }

        /// <summary>The settings read from the controller (null until read).</summary>
        public Profile? DeviceSettings
        {
            get => this.deviceSettings;
            set => this.Set(ref this.deviceSettings, value);
        }

        /// <summary>Id of the library profile assigned to this slot.</summary>
        public string? AssignedId
        {
            get => this.assignedId;
            set => this.Set(ref this.assignedId, value);
        }

        public bool IsActive
        {
            get => this.isActive;
            set => this.Set(ref this.isActive, value);
        }

        public SlotState State
        {
            get => this.state;
            set
            {
                this.Set(ref this.state, value);
                this.Raise(nameof(this.StateText));
                this.Raise(nameof(this.StateBrush));
            }
        }

        public string Detail
        {
            get => this.detail;
            set => this.Set(ref this.detail, value);
        }

        public string StateText => Loc.T("SlotState." + this.State);

        public Brush StateBrush
        {
            get
            {
                switch (this.State)
                {
                    case SlotState.Synced:
                        return SyncedBrush;

                    case SlotState.Different:
                        return DifferentBrush;

                    case SlotState.ReadFailed:
                        return FailedBrush;

                    case SlotState.Reading:
                    case SlotState.Writing:
                        return BusyBrush;

                    default:
                        return NeutralBrush;
                }
            }
        }

        private void OnLanguageChanged()
        {
            this.Raise(nameof(this.Header));
            this.Raise(nameof(this.StateText));
        }
    }
}