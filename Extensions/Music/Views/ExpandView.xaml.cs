using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Music;

public sealed partial class ExpandView : UserControl
{
    public Controller Controller { get; }

    public ExpandView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();
    }
}
