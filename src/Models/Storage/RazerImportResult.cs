namespace VR.WolverineTool.Models.Storage
{
    /// <param name="SlotNames">Profile name per controller slot, as Razer's app had them.</param>
    public record RazerImportResult(int Imported, int Skipped, Dictionary<int, string> SlotNames);
}