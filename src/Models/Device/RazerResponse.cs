namespace VR.WolverineTool.Models.Device
{
    /// <summary>A reply to a <see cref="RazerCommand"/>: the controller's status and the data bytes it returned.</summary>
    public record RazerResponse(byte Status, byte[] Data)
    {
        public const byte Busy = 1;
        public const byte Success = 2;
        public const byte Failure = 3;
        public const byte Timeout = 4;
        public const byte NotSupported = 5;

        public bool Ok => this.Status == Success;

        public string StatusText
        {
            get
            {
                switch (this.Status)
                {
                    case Success:
                        return "ok";

                    case Failure:
                        return "fail";

                    case Timeout:
                        return "timeout";

                    case NotSupported:
                        return "not supported";

                    default:
                        return "status " + this.Status;
                }
            }
        }
    }
}