using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class DockView : UserControl
{
    private readonly Controller _controller;

    public DockView(Controller controller)
    {
        _controller = controller;
        InitializeComponent();
        DataContext = controller;
    }
}