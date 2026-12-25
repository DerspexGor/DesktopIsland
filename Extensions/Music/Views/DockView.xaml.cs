using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;

namespace DesktopIsland.Extensions.Music;

public sealed partial class DockView : UserControl
{
    private const int WheelStep = 120;      // один щелчок колеса
    private const int ShiftMs = 200;
    private int _wheelDelta;                // тачпад шлёт мелкими порциями: копим
    private Storyboard? _shift;

    public Controller Controller { get; }

    public DockView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (!Controller.HasMultipleSessions)
            return;

        e.Handled = true;
        _wheelDelta += e.GetCurrentPoint(LayoutRoot).Properties.MouseWheelDelta;

        if (Math.Abs(_wheelDelta) < WheelStep)
            return;

        SwitchSession(next: _wheelDelta < 0);
        _wheelDelta = 0;
    }

    private void OnNextSessionClick(object sender, RoutedEventArgs e) => SwitchSession(next: true);

    /// <summary>Вперёд: стопка сдвигается, затем меняются данные. Назад: то же в обратном порядке.</summary>
    private void SwitchSession(bool next)
    {
        if (_shift?.GetCurrentState() == ClockState.Active)
            return;

        if (!next)
        {
            Controller.SelectPreviousSession();
            _shift = CreateShift(from: 1, to: 0);
            _shift.Begin();
            return;
        }

        var shift = CreateShift(from: 0, to: 1);

        shift.Completed += (_, _) =>
        {
            Controller.SelectNextSession();
            shift.Stop();                       // слои возвращаются на места уже с новыми обложками

            var fade = new Storyboard();
            Add(fade, TrackText, "Opacity", 0, 1);
            fade.Begin();
        };

        _shift = shift;
        shift.Begin();
    }

    /// <summary>0: стопка в покое. 1: передняя обложка ушла, остальные заняли место предыдущих.</summary>
    private Storyboard CreateShift(double from, double to)
    {
        var storyboard = new Storyboard();

        void Move(DependencyObject target, string property, double rest, double shifted) =>
            Add(storyboard, target, property,
                rest + (shifted - rest) * from,
                rest + (shifted - rest) * to);

        Move(FrontTransform, "TranslateX", 0, -12);
        Move(Front, "Opacity", 1, 0);
        Move(TrackText, "Opacity", 1, 0);

        Move(Back1Transform, "TranslateX", 0, -Back1.Margin.Left);
        Move(Back1Transform, "ScaleX", 1, Front.Width / Back1.Width);
        Move(Back1Transform, "ScaleY", 1, Front.Width / Back1.Width);
        Move(Back1Image, "Opacity", 0.6, 1);

        Move(Back2Transform, "TranslateX", 0, Back1.Margin.Left - Back2.Margin.Left);
        Move(Back2Transform, "ScaleX", 1, Back1.Width / Back2.Width);
        Move(Back2Transform, "ScaleY", 1, Back1.Width / Back2.Width);
        Move(Back2Image, "Opacity", 0.35, 0.6);

        return storyboard;
    }

    private static void Add(
        Storyboard storyboard, DependencyObject target, string property, double from, double to)
    {
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = TimeSpan.FromMilliseconds(ShiftMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };

        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        storyboard.Children.Add(animation);
    }
}
