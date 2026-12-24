using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.Diagnostics;

namespace DesktopIsland.Extensions.Music;

public sealed partial class DockView : UserControl
{
    private const int WheelStep = 120;      // один щелчок колеса
    private int _wheelDelta;                // тачпад шлёт мелкими порциями: копим

    public Controller Controller { get; }

    public DockView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        int delta = e.GetCurrentPoint(LayoutRoot).Properties.MouseWheelDelta;
        Debug.WriteLine($"[Music] wheel {delta}");

        if (!Controller.HasMultipleSessions)
            return;

        e.Handled = true;
        _wheelDelta += delta;

        if (Math.Abs(_wheelDelta) < WheelStep)
            return;

        if (_wheelDelta > 0)
            Controller.SelectPreviousSession();
        else
            Controller.SelectNextSession();

        _wheelDelta = 0;
    }
}
