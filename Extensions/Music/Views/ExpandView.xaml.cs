using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace DesktopIsland.Extensions.Music;

public sealed partial class ExpandView : UserControl
{
    public Controller Controller { get; }

    public ExpandView(Controller controller)
    {
        Controller = controller;
        InitializeComponent();

        // Slider помечает эти события обработанными, поэтому handledEventsToo
        SeekSlider.AddHandler(PointerPressedEvent, new PointerEventHandler(OnSeekStarted), true);
        SeekSlider.AddHandler(PointerReleasedEvent, new PointerEventHandler(OnSeekFinished), true);
        SeekSlider.AddHandler(PointerCaptureLostEvent, new PointerEventHandler(OnSeekFinished), true);
    }

    private void OnSeekStarted(object sender, PointerRoutedEventArgs e) => Controller.BeginSeek();

    private void OnSeekFinished(object sender, PointerRoutedEventArgs e) =>
        Controller.EndSeek(SeekSlider.Value);

    private void OnSessionSelected(object sender, SelectionChangedEventArgs e)
    {
        // Программная установка выбирает уже активный плеер: реагируем только на выбор пользователя
        if (sender is ListView { SelectedItem: MediaSessionItem { IsActive: false } session })
        {
            Controller.SelectSession(session);
            PlayerFlyout.Hide();
        }
    }
}
