namespace DesktopIsland.Extensions;

/// <summary>
/// Логгер расширения: выдаётся хостом (IExtensionHost.Log), пишет в ext-{id}.log.
/// throttleKey: записи одного уровня с одинаковым ключом пишутся не чаще раза в минуту,
/// остальные считаются и попадают в следующую запись как "(+N suppressed)".
/// </summary>
public interface ILogger
{
    void Info(string message);
    void Warn(string message, Exception? ex = null, string? throttleKey = null);
    void Error(string message, Exception? ex = null, string? throttleKey = null);
}
