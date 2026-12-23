using VR.WolverineTool.Interfaces;
using VR.WolverineTool.Models.Enums;
using VR.WolverineTool.Services.Device;

namespace VR.WolverineTool.Services
{
    public class ControllerSessionFactory : IControllerSessionFactory
    {
        private readonly IAppLog log;

        public ControllerSessionFactory(IAppLog log)
        {
            this.log = log;
        }

        public IControllerSession CreateXbox()
        {
            // No pause between polls: the transport itself waits for the reply.
            return new ControllerSession(new GipTransport(), this.log, ControllerMode.Xbox, TimeSpan.Zero, ControllerSession.DefaultRetryDelay, new ForegroundGate());
        }

        public IControllerSession CreatePc(string configPath)
        {
            return new ControllerSession(new HidFeatureTransport(configPath), this.log);
        }
    }
}
