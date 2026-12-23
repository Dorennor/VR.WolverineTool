using System.Buffers.Binary;
using System.Text;

using VR.WolverineTool.Helpers;
using VR.WolverineTool.Localization;
using VR.WolverineTool.Models;
using VR.WolverineTool.Models.Device;
using VR.WolverineTool.Models.Enums;

namespace VR.WolverineTool.Services.Device
{
    /// <summary>The controller's own name: 80 bytes of UTF-16 in two parts, available in Xbox mode only (docs/xbox-mode-protocol.md).</summary>
    public partial class ControllerSession
    {
        private const int ControllerNameBytes = 80;
        private const int ControllerNamePart = 40;

        public Task<string?> SetControllerNameAsync(string name)
        {
            if (this.Mode == ControllerMode.Pc)
                return Task.FromResult<string?>(Loc.T("E.PcNoRename"));

            return Task.Run(() => this.Locked(() => this.WriteControllerName(name)));
        }

        /// <summary>Empty when it can't be read (always in PC mode).</summary>
        private string ReadControllerName()
        {
            if (this.Mode == ControllerMode.Pc)
                return string.Empty;

            var text = new byte[ControllerNameBytes];

            for (var offset = 0; offset < ControllerNameBytes; offset += ControllerNamePart)
            {
                var data = this.Get(RazerCommands.ControllerName, 0, (byte)(offset >> 8), (byte)offset, 0, 0);

                // The reply repeats the offset it answers.
                if (data == null || data.Length < NameHeaderBytes + ControllerNamePart || BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(1)) != offset)
                    return string.Empty;

                data.AsSpan(NameHeaderBytes, ControllerNamePart).CopyTo(text.AsSpan(offset));
            }

            return DecodeName(text);
        }

        /// <summary>Null on success, otherwise the error.</summary>
        private string? WriteControllerName(string name)
        {
            var sanitized = Profile.Sanitize(name);

            if (!ControllerName.IsSane(sanitized))
                return Loc.T("E.ControllerNameRule");

            var text = new byte[ControllerNameBytes];
            Encoding.Unicode.GetBytes(sanitized).CopyTo(text, 0);

            for (var offset = 0; offset < ControllerNameBytes; offset += ControllerNamePart)
            {
                var part = text.AsSpan(offset, ControllerNamePart).ToArray();

                if (!this.Set(RazerCommands.SetControllerName, [0, (byte)(offset >> 8), (byte)offset, 0, ControllerNameBytes, .. part]))
                    return Loc.T("E.ControllerRejected");
            }

            var back = this.ReadControllerName();
            this.log.Write($"controller name write '{sanitized}'; read back '{back}'");

            if (back == sanitized)
                return null;

            return Loc.F("E.NameReadsAs", back);
        }
    }
}
