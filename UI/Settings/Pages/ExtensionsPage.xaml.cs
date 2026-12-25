using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.Collections.ObjectModel;

namespace DesktopIsland.UI;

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
        App.Instance.Ambient.Changed += Sync;
        App.Instance.Runtime.Changed += Sync;
        Sync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        App.Instance.Settings.Changed -= Sync;
        App.Instance.Settings.SaveFailed -= OnSaveFailed;
        App.Instance.Ambient.Changed -= Sync;
        App.Instance.Runtime.Changed -= Sync;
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

        var ambient = App.Instance.Ambient.Current;

        foreach (var row in Rows)
        {
            var extensionSettings = settings.For(row.Extension.Id);

            row.Apply(
                extensionSettings.Enabled,
                extensionSettings.Signals,
                extensionSettings.ShowInDock,
                ReferenceEquals(row.Extension, ambient),
                App.Instance.Runtime.GetFailure(row.Extension));
        }
    }

    // ───────────── Expansion ─────────────

    private void OnHeaderTapped(
        object sender,
        TappedRoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ExtensionRow row } header)
        {
            return;
        }

        // Тумблер и ручка обрабатывают собственные действия.
        if (VisualTreeUtil.HasAncestor(
            e.OriginalSource as DependencyObject,
            el => el is ToggleSwitch || IsGrip(el),
            stop: header))
        {
            return;
        }

        row.IsExpanded = !row.IsExpanded;
    }

    // ───────────── Drag handle ─────────────

    private void OnListPointerPressed(
        object sender,
        PointerRoutedEventArgs e)
    {
        _gripPressed = VisualTreeUtil.HasAncestor(e.OriginalSource as DependencyObject, IsGrip);
    }

    private static bool IsGrip(DependencyObject element) =>
        element is FrameworkElement { Tag: "grip" };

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

    private void OnShowInDockToggled(
        object sender,
        RoutedEventArgs e)
    {
        if (sender is not ToggleSwitch
            {
                DataContext: ExtensionRow row
            } toggle || toggle.IsOn == row.ShowInDock)
            return;

        Change(row, s => s.ShowInDock = toggle.IsOn);
    }

    private static void Change(
        ExtensionRow row,
        Action<ExtensionSettings> change)
    {
        App.Instance.Settings.Update(a =>
            change(a.Extensions.First(s => s.Id == row.Extension.Id)));
    }

    // ───────────── Logs ─────────────

    private void OnOpenLog(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ExtensionRow row })
            LogError.IsOpen = !LogLauncher.Open(row.LogPath);
    }

    private void OnShowLogInFolder(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ExtensionRow row })
            LogError.IsOpen = !LogLauncher.ShowInFolder(row.LogPath);
    }
}
