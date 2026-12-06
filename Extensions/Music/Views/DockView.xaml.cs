using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Music;

public sealed partial class DockView : UserControl
{
    public Controller Controller { get; }

    public DockView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();
    }
}
