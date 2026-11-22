using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Windows;

public sealed partial class ExpandWindow : Window
{
    private readonly Dictionary<IExtension, UIElement> _views = [];
    private bool _closed;

    public ExpandWindow()
    {
        InitializeComponent();

        WindowHelper.ConfigureOverlay(this);

        InitializeExtensions();
        AppWindow.MoveAndResize(WindowHelper.GetBottomLeftRect(
            this,
            IslandLayout.Width,
            IslandLayout.ExpandHeight,
            IslandLayout.Margin));

        Activated += OnWindowActivated;
        Closed += OnClosed;
    }

    private void InitializeExtensions()
    {
        ExtensionNavigation.ItemsSource = App.Instance.Extensions;

        ExtensionNavigation.Loaded += (_, _) =>
        {
            if (App.Instance.Extensions.Count > 0)
                ExtensionNavigation.SelectedIndex = 0;
        };
    }

    private void OnExtensionSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ExtensionNavigation.SelectedItem is not IExtension extension)
            return;

        // Один View на расширение, создаётся лениво
        if (!_views.TryGetValue(extension, out var view))
        {
            view = extension.CreateExpandView();
            _views[extension] = view;
        }

        ExtensionContent.Content = view;
    }

    private async void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
            return;

        await Task.Delay(150);

        if (_closed)
            return;

        if (!App.Instance.WindowManager.IsIslandForeground())
            Close();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true;
        Activated -= OnWindowActivated;
        Closed -= OnClosed;

        ExtensionContent.Content = null;
        _views.Clear();
    }
}