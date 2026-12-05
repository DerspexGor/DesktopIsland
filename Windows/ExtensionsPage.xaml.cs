
using System.Collections.ObjectModel;
using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace DesktopIsland.Windows;

public sealed partial class ExtensionsPage : UserControl
{
    private bool _gripPressed;

    public ObservableCollection<ExtensionRow> Rows { get; } =
        [.. App.Instance.Extensions.Select(e => new ExtensionRow(e))];

    public ExtensionsPage()
    {
        InitializeComponent();

        RowsList.AddHandler(
            PointerPressedEvent,
            new PointerEventHandler(OnListPointerPressed),
            handledEventsToo: true);

        Sync();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        App.Instance.Settings.Changed += Sync;
        App.Instance.Settings.SaveFailed += OnSaveFailed;
        Sync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        App.Instance.Settings.Changed -= Sync;
        App.Instance.Settings.SaveFailed -= OnSaveFailed;
    }

    private void OnSaveFailed(Exception ex)
    {
        SaveError.IsOpen = true;
    }

    private void Sync()
    {
        var settings = App.Instance.Settings;
        var order = settings.Current.Extensions;

        var wanted = Rows
            .OrderBy(r =>
            {
                int index = order.FindIndex(
                    s => s.Id == r.Extension.Id);

                return index < 0 ? int.MaxValue : index;
            })
            .ToList();

        for (int i = 0; i < wanted.Count; i++)
        {
            int current = Rows.IndexOf(wanted[i]);

            if (current != i)
                Rows.Move(current, i);
        }

        var ambient = App.Instance.AmbientExtension;

        foreach (var row in Rows)
        {
            var extensionSettings = settings.For(row.Extension.Id);

            row.Apply(
                extensionSettings.Enabled,
                extensionSettings.Signals,
                ReferenceEquals(row.Extension, ambient));
        }
    }

    // ───────────── Expansion ─────────────

    private void OnHeaderTapped(
        object sender,
        TappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement
            {
                DataContext: ExtensionRow row
            } header)
            return;

        // Тумблер и ручка обрабатывают собственные действия.
        if (IsInteractive(e.OriginalSource as DependencyObject, header))
            return;

        row.IsExpanded = !row.IsExpanded;
    }

    private static bool IsInteractive(
        DependencyObject? element,
        object header)
    {
        while (element is not null && !ReferenceEquals(element, header))
        {
            if (element is ToggleSwitch or FrameworkElement { Tag: "grip" })
                return true;

            element = VisualTreeHelper.GetParent(element);
        }

        return false;
    }

    // ───────────── Drag handle ─────────────

    private void OnListPointerPressed(
        object sender,
        PointerRoutedEventArgs e)
    {
        _gripPressed = IsGrip(e.OriginalSource as DependencyObject);
    }

    private static bool IsGrip(DependencyObject? element)
    {
        while (element is not null)
        {
            if (element is FrameworkElement { Tag: "grip" })
                return true;

            element = VisualTreeHelper.GetParent(element);
        }

        return false;
    }

    private void OnDragItemsStarting(
        object sender,
        DragItemsStartingEventArgs e)
    {
        if (!_gripPressed)
        {
            e.Cancel = true;
            return;
        }

        _gripPressed = false;
    }

    private void OnDragItemsCompleted(
        ListViewBase sender,
        DragItemsCompletedEventArgs args)
    {
        _gripPressed = false;

        var ids = Rows
            .Select(r => r.Extension.Id)
            .ToList();

        var currentIds = App.Instance.Settings.Current.Extensions
            .Select(s => s.Id)
            .Where(ids.Contains)
            .ToList();

        if (ids.SequenceEqual(currentIds))
            return;

        App.Instance.Settings.Update(a =>
        {
            var byId = a.Extensions.ToDictionary(s => s.Id);

            var ordered = ids
                .Where(byId.ContainsKey)
                .Select(id => byId[id])
                .ToList();

            var knownIds = ids.ToHashSet();

            ordered.AddRange(
                a.Extensions.Where(s => !knownIds.Contains(s.Id)));

            a.Extensions = ordered;
        });
    }

    // ───────────── Extension settings ─────────────

    private void OnEnabledToggled(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not ToggleSwitch
            {
                DataContext: ExtensionRow row
            } toggle || toggle.IsOn == row.Enabled)
            return;

        Change(row, s => s.Enabled = toggle.IsOn);
    }

    private void OnSignalsToggled(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not ToggleSwitch
            {
                DataContext: ExtensionRow row
            } toggle || toggle.IsOn == row.Signals)
            return;

        Change(row, s => s.Signals = toggle.IsOn);
    }

    private static void Change(
        ExtensionRow row,
        Action<ExtensionSettings> change)
    {
        App.Instance.Settings.Update(a =>
            change(a.Extensions.First(s => s.Id == row.Extension.Id)));
    }
}

public sealed class ExtensionRow(IExtension extension) : ObservableBase
{
    private bool _enabled;
    private bool _signals;
    private bool _isAmbient;
    private bool _isExpanded;

    public IExtension Extension { get; } = extension;

    public string Name => Extension.Name;

    public string Icon => Extension.Icon;

    public bool Enabled
    {
        get => _enabled;
        private set
        {
            if (SetProperty(ref _enabled, value))
                OnPropertyChanged(nameof(NameOpacity));
        }
    }

    public double NameOpacity => Enabled ? 1 : 0.5;

    public bool Signals
    {
        get => _signals;
        private set => SetProperty(ref _signals, value);
    }

    public bool IsAmbient
    {
        get => _isAmbient;
        private set => SetProperty(ref _isAmbient, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                OnPropertyChanged(nameof(ContentVisibility));
                OnPropertyChanged(nameof(ExpandGlyph));
            }
        }
    }

    public Visibility ContentVisibility =>
        IsExpanded ? Visibility.Visible : Visibility.Collapsed;

    public string ExpandGlyph =>
        IsExpanded ? "\uE70E" : "\uE70D";

    public void Apply(
        bool enabled,
        bool signals,
        bool isAmbient)
    {
        Enabled = enabled;
        Signals = signals;
        IsAmbient = isAmbient;
    }
}
