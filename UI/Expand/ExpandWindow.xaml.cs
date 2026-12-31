using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DesktopIsland.UI;

public sealed partial class ExpandWindow : Window
{
    private readonly Dictionary<IExtension, UIElement> _views = [];
    private bool _closed;
    private bool _refreshing;

    public string? SelectedExtensionId =>
        (ExtensionNavigation.SelectedItem as IExtension)?.Id;

    public ExpandWindow()
    {
        InitializeComponent();

        WindowHelper.ConfigureOverlay(this);

        InitializeExtensions();
        Reposition();

        ApplyTheme();
        App.Instance.Settings.Changed += ApplyTheme;

        Activated += OnWindowActivated;
        Closed += OnClosed;
    }

    private void ApplyTheme() => ThemeHelper.Apply(this);

    private void InitializeExtensions()
    {
        RefreshExtensions();
        App.Instance.Settings.Changed += RefreshExtensions;
        App.Instance.Runtime.Changed += RefreshExtensions;
    }

    public void SelectExtension(string id)
    {
        var extension = App.Instance.ActiveExtensions.FirstOrDefault(e => e.Id == id);
        if (extension is null) return;

        ExtensionNavigation.SelectedItem = extension;
    }

    public void Reposition() =>
        AppWindow.MoveAndResize(WindowHelper.GetBottomRect(
            this,
            IslandLayout.ExpandWidth,
            IslandLayout.ExpandHeight,
            IslandLayout.ExpandMargin,
            WindowHelper.GetDockSide(),
            App.Instance.WindowManager.GetDockRightEdge()));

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
            // Один View на расширение, создаётся лениво. Заглушку не кэшируем: следующий выбор попробует снова
            if (!_views.TryGetValue(extension, out var view))
            {
                if (TryCreateView(extension, out view))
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

    private static bool TryCreateView(IExtension extension, out UIElement view)
    {
        try
        {
            view = extension.CreateExpandView();
            return true;
        }
        catch (Exception ex)
        {
            // Вид не создался: заглушка, расширение остаётся включённым, следующий выбор попробует снова
            App.Instance.ReportError(extension, "CreateExpandView", ex);

            view = CreateFailedPlaceholder(extension);
            return false;
        }
    }

    private static UIElement CreateFailedPlaceholder(IExtension extension) => new StackPanel
    {
        Spacing = 12,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
        Children =
    {
        new FontIcon { Glyph = Glyphs.Warning, FontSize = 48, Opacity = 0.6 },
        new TextBlock
        {
            Text = $"{extension.Name} failed to load",
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center
        },
        new TextBlock
        {
            Text = $"Details are in ext-{extension.Id}.log",
            Style = (Style)Application.Current.Resources["SecondaryCaptionStyle"],
            TextAlignment = TextAlignment.Center
        }
    }
    };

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

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true;

        App.Instance.Settings.Changed -= RefreshExtensions;
        App.Instance.Settings.Changed -= ApplyTheme;
        App.Instance.Runtime.Changed -= RefreshExtensions;
        ExtensionContent.Content = null;
        _views.Clear();
    }
}
