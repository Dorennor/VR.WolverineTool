namespace VR.WolverineTool.Models.Device
{
    public record HealthCheckResult(bool Healthy, DeviceInfo Info, string Reason);
}