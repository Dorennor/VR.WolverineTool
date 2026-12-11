using ControllerAPIs;

using WolverineTool.Services;

namespace WolverineTool.Interfaces
{
    public interface IWolverineDeviceFactory
    {
        WolverineDevice Create(HaileyControllerObject controller);
    }
}