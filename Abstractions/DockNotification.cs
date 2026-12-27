using Microsoft.UI.Xaml.Media;

namespace DesktopIsland.Extensions;

public enum NotificationPriority { Low, Normal, High, Critical }
public enum NotificationMode { Transient, Persistent }

public sealed record DockNotification(
    string Key,
    string Title,
    string? Subtitle,
    string Glyph,
    NotificationPriority Priority = NotificationPriority.Normal,
    NotificationMode Mode = NotificationMode.Transient,
    TimeSpan? Duration = null,
    double? Progress = null,
    Action? OnClick = null,
    ImageSource? Image = null);