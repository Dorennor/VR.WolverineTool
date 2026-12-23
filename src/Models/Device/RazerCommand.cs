namespace VR.WolverineTool.Models.Device
{
    /// <summary>
    /// One command of Razer's HID protocol: data size, command class and command id. Get commands have bit 7 of the id
    /// set; the matching set command is the same id without it.
    /// </summary>
    public readonly record struct RazerCommand(byte Size, byte Class, byte Id)
    {
        public bool IsGet => (this.Id & 0x80) != 0;

        public override string ToString()
        {
            return $"{this.Class:X2}/{this.Id:X2}";
        }
    }
}