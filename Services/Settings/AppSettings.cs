using System.Text.Json.Serialization;

namespace DesktopIsland.Services;

public sealed class AppSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public DockSettings Dock { get; set; } = new();
    public List<ExtensionSettings> Extensions { get; set; } = [];
}

public sealed class DockSettings
{
    public bool AutoHide { get; set; } = false;
}

public sealed class ExtensionSettings
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool Signals { get; set; } = true;
    public bool ShowInDock { get; set; } = true;
}

// Source generator вместо рефлексии: JSON не зависит от trimming/AOT
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
