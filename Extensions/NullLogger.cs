namespace DesktopIsland.Extensions;

/// <summary>Логгер-заглушка: значение по умолчанию, пока расширение не подключено к хосту.</summary>
public sealed class NullLogger : ILogger
{
    public static readonly NullLogger Instance = new();

    public void Info(string message) { }
    public void Warn(string message, Exception? ex = null, string? throttleKey = null) { }
    public void Error(string message, Exception? ex = null, string? throttleKey = null) { }
}
