using System.Collections.ObjectModel;

namespace DesktopIsland.Extensions.Docker;

/// <summary>Контейнеры, сгруппированные по compose-проектам. Синхронизируется со списком от Docker.</summary>
public sealed class ContainerGroups
{
    private const string OtherProject = "Other";

    private readonly Dictionary<string, ContainerItem> _containers = [];
    private readonly Dictionary<string, ProjectItem> _projects = [];

    public ObservableCollection<ProjectItem> Projects { get; } = [];

    public IEnumerable<ContainerItem> Running => _containers.Values.Where(c => c.IsRunning);

    /// <summary>Приводит коллекции в соответствие со списком от Docker, не пересоздавая элементы.</summary>
    public void Apply(List<ContainerInfo> list)
    {
        foreach (var info in list)
        {
            if (_containers.TryGetValue(info.Id, out var item))
            {
                item.Update(info);
                continue;
            }

            item = new ContainerItem(info.Id, GetProject(info.Project ?? OtherProject));
            item.Update(info);                 // имя нужно до вставки: по нему сортируем
            _containers[info.Id] = item;
            InsertSorted(item.Project.Containers, item, ByName);
        }

        // Удалённые контейнеры и опустевшие группы
        var alive = list.Select(i => i.Id).ToHashSet();

        foreach (var item in _containers.Values.Where(c => !alive.Contains(c.Id)).ToList())
        {
            _containers.Remove(item.Id);
            item.Project.Containers.Remove(item);

            if (item.Project.Containers.Count == 0)
            {
                Projects.Remove(item.Project);
                _projects.Remove(item.Project.Name);
            }
        }

        foreach (var project in Projects)
            project.NotifyChanged();
    }

    private ProjectItem GetProject(string name)
    {
        if (_projects.TryGetValue(name, out var project))
            return project;

        project = new ProjectItem(name);
        _projects[name] = project;
        InsertSorted(Projects, project, ByProject);
        return project;
    }

    private static int ByName(ContainerItem a, ContainerItem b) =>
        string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);

    // "Other" всегда в конце
    private static int ByProject(ProjectItem a, ProjectItem b)
    {
        bool aOther = a.Name == OtherProject, bOther = b.Name == OtherProject;
        return aOther != bOther
            ? (aOther ? 1 : -1)
            : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
    }

    private static void InsertSorted<T>(ObservableCollection<T> list, T item, Comparison<T> compare)
    {
        int index = 0;

        while (index < list.Count && compare(list[index], item) <= 0)
            index++;

        list.Insert(index, item);
    }
}