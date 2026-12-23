namespace VR.WolverineTool.Interfaces
{
    public interface IControllerSessionFactory
    {
        /// <summary>Xbox mode: opens Windows' Xbox controller driver. Can take a few seconds; throws when the controller isn't there.</summary>
        IControllerSession CreateXbox();

        /// <summary>PC mode: opens the HID configuration interface at <paramref name="configPath"/>.</summary>
        IControllerSession CreatePc(string configPath);
    }
}
