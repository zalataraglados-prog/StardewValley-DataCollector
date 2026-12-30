using StardewModdingAPI;

namespace StardewDataCollector;

public sealed class CollectorConfig
{
    public SButton ToggleKey { get; set; } = SButton.None;
    public SButton MarkKey { get; set; } = SButton.None;
    public bool AutoStart { get; set; } = false;
    public bool CaptureInputs { get; set; } = true;
    public bool HourlySnapshots { get; set; } = true;
    public bool SnapshotOnWarp { get; set; } = true;
    public string OutputRoot { get; set; } = "Recordings";
}
