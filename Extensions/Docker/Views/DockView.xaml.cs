using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Docker;

public sealed partial class DockView : UserControl
{

    public DockView(Controller controller)
    {
        InitializeComponent();
        DataContext = controller;
    }
}