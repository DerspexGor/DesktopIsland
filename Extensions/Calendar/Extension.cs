using DesktopIsland.Extensions.Calendar.Views;
using Microsoft.UI.Xaml;

namespace DesktopIsland.Extensions.Calendar;

public sealed partial class Extension : IExtension
{
    public string Id => "calendar";
    public string Name => "Calendar";
    public string Icon => "\uE163";

    public FrameworkElement CreateDockView()
    {
        return new DockView();
    }

    public FrameworkElement CreateExpandView()
    {
        return new ExpandView();
    }
}