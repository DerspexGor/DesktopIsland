using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.Windows;

public sealed partial class ExpandWindow : Window
{
    private string? _initialExtensionId;
    public string? SelectedExtensionId => 
        (ExtensionNavigation.SelectedItem as IExtension)?.Id;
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
        var list = App.Instance.Extensions;
        ExtensionNavigation.ItemsSource = list;

        if (list.Count == 0) return;

        ExtensionNavigation.SelectedItem =
            list.FirstOrDefault(e => e.Id == _initialExtensionId) ?? list[0];
    }

    public void SelectExtension(string id)
    {
        var extension = App.Instance.Extensions.FirstOrDefault(e => e.Id == id);
        if (extension is null) return;

        if (ExtensionNavigation.IsLoaded)
            ExtensionNavigation.SelectedItem = extension;
        else
            _initialExtensionId = id;   // окно только что создано, Loaded ещё не было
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