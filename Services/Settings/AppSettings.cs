using System.Text.Json.Serialization;

namespace DesktopIsland.Services;

/// <summary>Тема Expand и Settings. Dock всегда следует за системой.</summary>
public enum AppTheme { System, Light, Dark }

public sealed class AppSettings
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public AppTheme Theme { get; set; } = AppTheme.System;
    public DockSettings Dock { get; set; } = new();
    public List<ExtensionSettings> Extensions { get; set; } = [];

    /// <summary>Настройки удалённых с сохранением данных: вернутся при повторной установке.</summary>
    public List<ExtensionSettings> Removed { get; set; } = [];
}

public sealed class DockSettings
{
    public bool AutoHide { get; set; } = false;

    /// <summary>false: Dock обходит соседа сам. true: стоит на заданном расстоянии от неподвижного края.</summary>
    public bool ManualPosition { get; set; }

    /// <summary>Авто: зазор до соседа (Widgets, край панели или трей), DIP.</summary>
    public double AutoGap { get; set; } = 8;

    /// <summary>Вручную, Start по центру: от левого края панели, DIP.</summary>
    public double ManualOffsetLeft { get; set; } = 62;

    /// <summary>Вручную, Start слева: от трея, DIP.</summary>
    public double ManualOffsetRight { get; set; } = 64;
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
