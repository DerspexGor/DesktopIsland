using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.UI;

public sealed partial class ExpandWindow : Window
{
    public string? SelectedExtensionId =>
        (ExtensionNavigation.SelectedItem as IExtension)?.Id;
    private readonly Dictionary<IExtension, UIElement> _views = [];
    private bool _closed;
    private bool _refreshing;

    public ExpandWindow()
    {
        InitializeComponent();

        WindowHelper.ConfigureOverlay(this);

        InitializeExtensions();
        Reposition();

        Activated += OnWindowActivated;
        Closed += OnClosed;
    }

    private void InitializeExtensions()
    {
        RefreshExtensions();
        App.Instance.Settings.Changed += RefreshExtensions;
    }

    public void SelectExtension(string id)
    {
        var extension = App.Instance.ActiveExtensions.FirstOrDefault(e => e.Id == id);
        if (extension is null) return;

        ExtensionNavigation.SelectedItem = extension;
    }

    /// <summary>Список включённых изменился (включили, выключили, поменяли порядок): пересобрать навигацию.</summary>
    private void RefreshExtensions()
    {
        var active = App.Instance.ActiveExtensions;
        var selected = ExtensionNavigation.SelectedItem as IExtension;

        // View выключенных расширений больше не нужны
        foreach (var gone in _views.Keys.Where(e => !active.Contains(e)).ToList())
            _views.Remove(gone);

        var next = selected is not null && active.Contains(selected)
            ? selected
            : active.FirstOrDefault();

        _refreshing = true;
        ExtensionNavigation.ItemsSource = active;
        ExtensionNavigation.SelectedItem = next;
        _refreshing = false;

        ShowSelected();
    }

    private void OnExtensionSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing)
            return;

        ShowSelected();
    }

    private void ShowSelected()
    {
        if (ExtensionNavigation.SelectedItem is IExtension extension)
        {
            // Один View на расширение, создаётся лениво
            if (!_views.TryGetValue(extension, out var view))
            {
                view = extension.CreateExpandView();
                _views[extension] = view;
            }

            ExtensionContent.Content = view;
        }
        else
        {
            ExtensionContent.Content = null;   // включённых расширений нет
        }

        App.Instance.WindowManager.NotifyExpandChanged();
    }

    private async void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
            return;

        await Task.Delay(150);

        if (_closed)
            return;

        if (!App.Instance.WindowManager.IsIslandForeground())
            App.Instance.WindowManager.HideExpand();
    }

    public void Reposition() =>
        AppWindow.MoveAndResize(WindowHelper.GetBottomLeftRect(
            this,
            IslandLayout.ExpandWidth,
            IslandLayout.ExpandHeight,
            IslandLayout.ExpandMargin));

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true;

        App.Instance.Settings.Changed -= RefreshExtensions;
        ExtensionContent.Content = null;
        _views.Clear();
    }
}
