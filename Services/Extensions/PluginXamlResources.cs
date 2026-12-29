using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Markup;
using Microsoft.Windows.ApplicationModel.Resources;
using System.Collections;
using System.Diagnostics;
using System.Reflection;

namespace DesktopIsland.Services;

/// <summary>
/// Скомпилированный XAML внешних расширений. WinUI не находит XBF плагина в ресурсах приложения,
/// и по имени сборки (первый сегмент пути) запрос направляется в папку этого плагина.
/// </summary>
internal static class PluginXamlResources
{
    private const BindingFlags InstanceProperties = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string FilesPrefix = "Files/";

    private static readonly HashSet<Assembly> RegisteredAssemblies = [];

    // Имя сборки плагина -> его Id и папка
    private static readonly Dictionary<string, (string Id, string Folder)> Plugins =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Вызывать до App.InitializeComponent.</summary>
    public static void Attach(Application app) =>
        app.ResourceManagerRequested += (_, e) =>
        {
            var manager = new ResourceManager();
            manager.ResourceNotFound += OnResourceNotFound;
            e.CustomResourceManager = manager;
        };

    public static void Register(Assembly assembly, string folder)
    {
        if (RegisteredAssemblies.Contains(assembly))
            return;

        string assemblyName = assembly.GetName().Name
            ?? throw new InvalidOperationException("Plugin assembly has no name");
        string priName = assemblyName + ".pri";

        // Нет PRI: у плагина нет скомпилированного XAML
        if (!File.Exists(Path.Combine(folder, priName)))
            return;

        // Имя папки равно Id (без учёта регистра), а Id всегда в нижнем регистре
        string id = Path.GetFileName(folder).ToLowerInvariant();

        if (Plugins.TryGetValue(assemblyName, out var other))
            throw new InvalidOperationException(
                $"Assembly name '{assemblyName}' is already used by extension '{other.Id}'");

        var metadataProviders = assembly.GetExportedTypes()
            .Where(type => typeof(IXamlMetadataProvider).IsAssignableFrom(type) && !type.IsAbstract)
            .Select(type => Activator.CreateInstance(type) as IXamlMetadataProvider
                ?? throw new InvalidOperationException($"Couldn't create XAML metadata provider '{type.FullName}'"))
            .ToArray();

        if (metadataProviders.Length == 0)
            throw new InvalidOperationException($"Plugin '{assemblyName}' has a PRI file but no XAML metadata provider");

        RegisterMetadataProviders(metadataProviders);
        Plugins.Add(assemblyName, (id, folder));
        RegisteredAssemblies.Add(assembly);

        AppLog.Info($"Extension '{id}': XAML resources registered ({priName})");
    }

    private static void OnResourceNotFound(ResourceManager sender, ResourceNotFoundEventArgs args)
    {
        try
        {
            string name = args.Name.Replace('\\', '/');

            if (name.StartsWith(FilesPrefix, StringComparison.OrdinalIgnoreCase))
                name = name[FilesPrefix.Length..];

            // Чужие запросы (приложение, встроенные расширения) не трогаем
            int slash = name.IndexOf('/');
            if (slash <= 0 || !Plugins.TryGetValue(name[..slash], out var plugin))
                return;

            string path = Path.Combine(plugin.Folder, name.Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(path))
            {
                AppLog.Warn(
                    $"Extension '{plugin.Id}': XAML resource not found. URI: ms-appx:///{name}; expected file: {path}",
                    throttleKey: $"plugin-xaml-missing:{path}");
                return;
            }

            args.SetResolvedCandidate(new ResourceCandidate(ResourceCandidateKind.FilePath, path));

            // Только отладчик: в файл лога успешные запросы не пишутся
            Debug.WriteLine($"[PluginXaml] {plugin.Id}: ms-appx:///{name} -> {path}");
        }
        catch (Exception ex)
        {
            AppLog.Error($"Plugin XAML redirect failed for '{args.Name}'", ex, throttleKey: "plugin-xaml");
        }
    }

    private static void RegisterMetadataProviders(IEnumerable<IXamlMetadataProvider> metadataProviders)
    {
        // WinUI has no public API for adding a component metadata provider after app startup.
        object app = Application.Current
            ?? throw new InvalidOperationException("WinUI application is not initialized");
        PropertyInfo appProviderProperty = app.GetType().GetProperty("_AppProvider", InstanceProperties)
            ?? throw new InvalidOperationException("Couldn't find the app XAML metadata provider");
        object appProvider = appProviderProperty.GetValue(app)
            ?? throw new InvalidOperationException("Couldn't initialize the app XAML metadata provider");
        PropertyInfo typeInfoProviderProperty = appProvider.GetType().GetProperty("Provider", InstanceProperties)
            ?? throw new InvalidOperationException("Couldn't find the app XAML type information provider");
        object typeInfoProvider = typeInfoProviderProperty.GetValue(appProvider)
            ?? throw new InvalidOperationException("Couldn't initialize the app XAML type information provider");
        PropertyInfo otherProvidersProperty = typeInfoProvider.GetType().GetProperty("OtherProviders", InstanceProperties)
            ?? throw new InvalidOperationException("Couldn't find the app's extension XAML metadata provider list");

        if (otherProvidersProperty.GetValue(typeInfoProvider) is not IList providers)
            throw new InvalidOperationException("The app XAML metadata provider list is unavailable");

        foreach (var provider in metadataProviders)
            providers.Add(provider);

        ClearTypeCache(typeInfoProvider, "_xamlTypeCacheByName");
        ClearTypeCache(typeInfoProvider, "_xamlTypeCacheByType");
        ClearTypeCache(typeInfoProvider, "_xamlMembers");
    }

    private static void ClearTypeCache(object typeInfoProvider, string fieldName)
    {
        FieldInfo? field = typeInfoProvider.GetType().GetField(fieldName, InstanceFields);

        if (field?.GetValue(typeInfoProvider) is IDictionary cache)
            cache.Clear();
    }
}
