using ControllerAPIs;

using WolverineTool.Interfaces;

namespace WolverineTool.Services
{
    public class WolverineDeviceFactory : IWolverineDeviceFactory
    {
        private readonly IAppLog log;

        public WolverineDeviceFactory(IAppLog log)
        {
            this.log = log;
        }

        public WolverineDevice Create(HaileyControllerObject controller)
        {
            return new WolverineDevice(controller, this.log);
        }
    }
}