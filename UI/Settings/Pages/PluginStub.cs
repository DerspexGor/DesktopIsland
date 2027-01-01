using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;

namespace DesktopIsland.UI;

/// <summary>
/// Незагруженное расширение в общем списке: только данные из manifest.json, код не загружен.
/// В App.Extensions не попадает и настроек не имеет.
/// </summary>
internal sealed partial class PluginStub(PluginInfo plugin) : IExtension
{
    public string Id => plugin.Id;
    public string Name => plugin.Name;
    public string Icon => Glyphs.Extension;
    public string IconPath => Path.Combine(plugin.Folder, plugin.Icon);

    public FrameworkElement CreateExpandView() => throw new NotSupportedException();
}
