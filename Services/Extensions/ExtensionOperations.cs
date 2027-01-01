using System.Text.Json;

namespace DesktopIsland.Services;

public enum OperationKind { Install, Uninstall }

/// <param name="OldVersion">Версия заменяемых файлов: имя папки в backup.</param>
public sealed record ExtensionOperation(string Id, OperationKind Kind, string? OldVersion = null, bool DeleteData = false);

/// <summary>
/// Изменение файлов расширений с журналом operations.json: запись до изменения, стирается после Complete.
/// Все шаги повторяемы, поэтому прерванная операция доделывается при следующем запуске.
/// Без WinUI: компилируется тестами. Не потокобезопасен (UI-поток).
/// </summary>
public sealed class ExtensionOperations(string root, string dataRoot)
{
    private string JournalPath => Path.Combine(root, "operations.json");
    private string Current(string id) => Path.Combine(root, id);
    private string Staged(string id) => Path.Combine(root, ".pending", id);
    private string BackupsOf(string id) => Path.Combine(root, ".backup", id);

    public IReadOnlyList<ExtensionOperation> All => Read();

    public ExtensionOperation? Find(string id) => Read().FirstOrDefault(o => o.Id == id);

    /// <summary>Папки сохранённых версий, последняя первой.</summary>
    public List<string> Backups(string id) =>
        Directory.Exists(BackupsOf(id))
            ? [.. Directory.GetDirectories(BackupsOf(id)).OrderByDescending(Directory.GetLastWriteTimeUtc)]
            : [];

    /// <summary>Id без установленной папки, у которых есть сохранённые версии.</summary>
    public List<string> RemovedWithBackups()
    {
        string backups = Path.Combine(root, ".backup");

        if (!Directory.Exists(backups))
            return [];

        return [.. Directory.GetDirectories(backups)
            .Select(d => Path.GetFileName(d)!)
            .Where(id => ExtensionManifest.IsValidId(id) && !Directory.Exists(Current(id)) && Backups(id).Count > 0)
            .Order(StringComparer.Ordinal)];
    }

    public void ScheduleInstall(string id, string preparedFolder, string? oldVersion)
    {
        Cancel(id);
        Directory.CreateDirectory(Path.GetDirectoryName(Staged(id))!);
        Directory.Move(preparedFolder, Staged(id));
        Write([.. Read(), new ExtensionOperation(id, OperationKind.Install, oldVersion)]);
    }

    public void ScheduleUninstall(string id, string? oldVersion, bool deleteData)
    {
        Cancel(id);
        Write([.. Read(), new ExtensionOperation(id, OperationKind.Uninstall, oldVersion, deleteData)]);
    }

    public void Cancel(string id)
    {
        Write([.. Read().Where(o => o.Id != id)]);
        Delete(Staged(id));
    }

    /// <summary>Выполняет изменения файлов. Запись остаётся в журнале до Complete.</summary>
    public void Execute(ExtensionOperation op)
    {
        if (op.Kind == OperationKind.Uninstall)
        {
            if (Directory.Exists(Current(op.Id)))
                MoveToBackup(op);

            if (op.DeleteData)
            {
                Delete(Path.Combine(dataRoot, op.Id));
                Delete(BackupsOf(op.Id));
            }

            return;
        }

        if (!Directory.Exists(Staged(op.Id)))
        {
            // Уже выполнено, либо подготовленные файлы пропали: тогда текущие не тронуты
            if (Directory.Exists(Current(op.Id)))
                return;

            throw new DirectoryNotFoundException($"Prepared files of '{op.Id}' are missing");
        }

        string? backup = Directory.Exists(Current(op.Id)) ? MoveToBackup(op) : null;

        try
        {
            Directory.Move(Staged(op.Id), Current(op.Id));
        }
        catch when (backup is not null)
        {
            Directory.Move(backup, Current(op.Id));
            throw;
        }
    }

    /// <summary>Настройки и доверие обновлены: запись можно стереть.</summary>
    public void Complete(string id) => Write([.. Read().Where(o => o.Id != id)]);

    private string MoveToBackup(ExtensionOperation op)
    {
        string target = Path.Combine(BackupsOf(op.Id),
            string.IsNullOrEmpty(op.OldVersion) ? "unknown" : op.OldVersion);

        Delete(target);     // копия той же версии заменяется
        Directory.CreateDirectory(BackupsOf(op.Id));
        Directory.Move(Current(op.Id), target);
        Directory.SetLastWriteTimeUtc(target, DateTime.UtcNow);
        return target;
    }

    private static void Delete(string folder)
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    private List<ExtensionOperation> Read()
    {
        if (!File.Exists(JournalPath))
            return [];

        try
        {
            var list = JsonSerializer.Deserialize<List<ExtensionOperation>>(File.ReadAllText(JournalPath)) ?? [];

            // Id попадает в пути удаления: чужое значение из файла не принимаем
            return [.. list.Where(o => ExtensionManifest.IsValidId(o.Id))];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private void Write(List<ExtensionOperation> operations)
    {
        if (operations.Count == 0)
        {
            if (File.Exists(JournalPath))
                File.Delete(JournalPath);
            return;
        }

        Directory.CreateDirectory(root);
        File.WriteAllText(JournalPath + ".tmp", JsonSerializer.Serialize(operations));
        File.Move(JournalPath + ".tmp", JournalPath, overwrite: true);
    }
}
