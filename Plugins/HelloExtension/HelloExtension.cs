using DesktopIsland.Extensions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Markup;

namespace HelloExtension;

public sealed class Extension : IExtension
{
    public string Id => "hello";
    public string Name => "Hello";
    public string Icon => "\uE76E";

    public FrameworkElement CreateExpandView()
    {
        // XAML читается во время работы из файла рядом с DLL
        string folder = Path.GetDirectoryName(typeof(Extension).Assembly.Location)!;
        return (FrameworkElement)XamlReader.Load(File.ReadAllText(Path.Combine(folder, "View.xaml")));
    }
}
