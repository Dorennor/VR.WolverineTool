using ControllerAPIs;

using WolverineTool.Interfaces;
using WolverineTool.Services.Hid;

namespace WolverineTool.Services
{
    public class ControllerSessionFactory : IControllerSessionFactory
    {
        private readonly IAppLog log;

        public ControllerSessionFactory(IAppLog log)
        {
            this.log = log;
        }

        public IControllerSession CreateXbox(HaileyControllerObject controller)
        {
            return new WolverineDevice(controller, this.log);
        }

        public IControllerSession CreatePc(string configPath)
        {
            return new HidControllerSession(new HidFeatureTransport(configPath), this.log);
        }
    }
}
