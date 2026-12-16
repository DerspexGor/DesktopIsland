using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Extensions.Playground;

public sealed partial class ExpandView : UserControl
{
    private readonly Controller _controller;

    public ExpandView(Controller controller)
    {
        _controller = controller;
        InitializeComponent();

        PriorityBox.ItemsSource = Enum.GetValues<NotificationPriority>();
        PriorityBox.SelectedItem = NotificationPriority.Normal;

        ModeBox.ItemsSource = Enum.GetValues<NotificationMode>();
        ModeBox.SelectedItem = NotificationMode.Transient;

        GlyphBox.SelectedIndex = 0;
    }

    private int DelayMs => DelayBox.IsChecked == true ? 3000 : 0;

    private string CurrentKey => KeyBox.Text.Trim() is { Length: > 0 } key ? key : "test";

    private async void OnPostClick(object sender, RoutedEventArgs e)
    {
        var notification = new DockNotification(
            Key: CurrentKey,
            Title: TitleBox.Text,
            Subtitle: string.IsNullOrWhiteSpace(SubtitleBox.Text) ? null : SubtitleBox.Text,
            Glyph: (string)((ComboBoxItem)GlyphBox.SelectedItem).Tag,
            Priority: (NotificationPriority)PriorityBox.SelectedItem,
            Mode: (NotificationMode)ModeBox.SelectedItem,
            Duration: double.IsNaN(DurationBox.Value) ? null : TimeSpan.FromSeconds(DurationBox.Value),
            Progress: ProgressBox.IsChecked == true ? ProgressSlider.Value : null,
            Image: ImageBox.IsChecked == true ? Controller.CreateImage() : null);

        await _controller.PostAsync(notification, DelayMs);
    }

    private void OnWithdrawClick(object sender, RoutedEventArgs e) => _controller.Withdraw(CurrentKey);

    private void OnWithdrawAllClick(object sender, RoutedEventArgs e) => _controller.WithdrawAll();

    private void OnArmExpandFaultClick(object sender, RoutedEventArgs e) => _controller.ArmExpandViewFault();

    private void OnDockFaultClick(object sender, RoutedEventArgs e) => _controller.StartFailingAmbient();

    private void OnAmbientOffClick(object sender, RoutedEventArgs e) => _controller.StopAmbient();

    private async void OnPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string name })
            await _controller.RunPresetAsync(name, DelayMs);
    }
}
