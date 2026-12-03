using System.Text.Json.Serialization;

namespace DesktopIsland.Services;

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public DockSettings Dock { get; set; } = new();
    public List<ExtensionSettings> Extensions { get; set; } = [];
}

public sealed class DockSettings
{
    public bool AutoHide { get; set; } = true;
}

public sealed class ExtensionSettings
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool Signals { get; set; } = true;
}

// Source generator вместо рефлексии: в Release включён PublishTrimmed, рефлексивный JSON под ним ломается
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;