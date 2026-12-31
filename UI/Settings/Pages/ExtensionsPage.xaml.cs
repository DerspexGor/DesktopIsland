using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.Collections.ObjectModel;
using Windows.Storage.Pickers;

namespace DesktopIsland.UI;

public sealed partial class ExtensionsPage : UserControl
{
    private bool _gripPressed;

    public ObservableCollection<ExtensionRow> Rows { get; } = [];

    public ExtensionsPage()
    {
        InitializeComponent();

        RowsList.AddHandler(
            PointerPressedEvent,
            new PointerEventHandler(OnListPointerPressed),
            handledEventsToo: true);

        BuildRows();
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
            if (row.IsStub)
            {
                row.Apply(false, false, false, false, null);
                continue;
            }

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
            .Where(r => !r.IsStub)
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

    // ───────────── External extensions ─────────────

    /// <summary>Общий список: подключённые расширения и найденные, но не подключённые внешние.</summary>
    private void BuildRows()
    {
        var expanded = Rows.Where(r => r.IsExpanded).Select(r => r.Extension.Id).ToHashSet();
        var plugins = PluginStore.Scan();
        var connected = App.Instance.Extensions;

        Rows.Clear();

        foreach (var extension in connected)
        {
            bool external = extension.GetType().Assembly != typeof(App).Assembly;

            Rows.Add(new ExtensionRow(extension)
            {
                Plugin = external ? plugins.FirstOrDefault(p => p.Id == extension.Id && !p.Bundled) : null
            });
        }

        foreach (var plugin in plugins.Where(p => !p.Bundled && !connected.Any(e => e.Id == p.Id)))
            Rows.Add(new ExtensionRow(new PluginStub(plugin)) { Plugin = plugin });
        
        foreach (var row in Rows)
            row.IsExpanded = expanded.Contains(row.Extension.Id);

        Sync();
        ShowFooter(restartNeeded: Rows.Any(r => r.Plugin is { } p && PluginStore.NeedsRestart(p)));
    }

    private void ShowFooter(bool restartNeeded)
    {
        PluginList.Children.Clear();

        if (restartNeeded)
        {
            var restart = new Button { Content = "Restart app" };
            restart.Click += (_, _) => App.Instance.Restart();

            PluginList.Children.Add(new InfoBar
            {
                IsOpen = true,
                IsClosable = false,
                Severity = InfoBarSeverity.Warning,
                Title = "Restart needed",
                Message = "Some extension code is still loaded in memory.",
                ActionButton = restart
            });
        }

        var install = new Button { Content = "Install .zip" };
        install.Click += OnInstallPluginClick;
        PluginList.Children.Add(install);

        var open = new HyperlinkButton { Content = "Open external extensions folder", Padding = new Thickness(0) };
        open.Click += (_, _) => OpenFolder(PluginStore.Root);
        PluginList.Children.Add(open);
    }

    private async void OnInstallPluginClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.Downloads
            };
            picker.FileTypeFilter.Add(".zip");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, App.Instance.WindowManager.SettingsWindowHandle);

            var file = await picker.PickSingleFileAsync();

            if (file is null)
                return;

            var plugin = PluginStore.InstallZip(file.Path);
            BuildRows();
            App.Instance.Settings.Update(_ => { });
            AppLog.Info($"Extension '{plugin.Id}' installed from ZIP");
        }
        catch (Exception ex)
        {
            AppLog.Error("Couldn't install extension from ZIP", ex);
            LogError.IsOpen = true;
            LogError.Title = "Couldn't install extension";
            LogError.Message = ex.Message;
        }
    }

    private void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            LogError.IsOpen = !LogLauncher.ShowInFolder(Path.Combine(folder, "manifest.json"));
        }
        catch (Exception ex)
        {
            AppLog.Warn("Couldn't open the extensions folder", ex);
        }
    }

    private void OnOpenPluginFolder(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ExtensionRow { Plugin: { } plugin } })
            OpenFolder(plugin.Folder);
    }

    private async void OnPluginActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ExtensionRow { Plugin: { } plugin } })
            await TogglePluginAsync(plugin, plugin.Approved);
    }

    private async Task TogglePluginAsync(PluginInfo plugin, bool approved)
    {
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = $"{(approved ? "Deactivate" : "Activate")} {plugin.Name}?",
                Content = approved
                    ? "It is turned off now."
                    : "This extension runs with your full user rights. Activate only code you trust.",
                PrimaryButtonText = approved ? "Deactivate" : "Activate",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                return;

            // Файлы могли измениться, пока был открыт диалог: подтверждение относится к старым
            var current = PluginStore.Scan().FirstOrDefault(p => p.Id == plugin.Id);

            if (current is null || current.Hash != plugin.Hash)
            {
                BuildRows();
                return;
            }

            PluginStore.SetApproved(plugin, !approved);

            try
            {
                ApplyPlugin(plugin, !approved);
            }
            catch when (!approved)
            {
                PluginStore.SetApproved(plugin, false);    // не подключилось: активацию отменяем
                BuildRows();
                throw;                                     // причину запишет внешний catch
            }
        }
        catch (Exception ex)
        {
            AppLog.Error($"Couldn't change extension '{plugin.Id}'", ex);
        }
    }

    private void ApplyPlugin(PluginInfo plugin, bool activate)
    {
        var app = App.Instance;

        if (activate)
        {
            if (!PluginStore.NeedsRestart(plugin))
                app.AddPlugin(plugin);
        }
        else if (app.Extensions.FirstOrDefault(x => x.Id == plugin.Id
                     && x.GetType().Assembly != typeof(App).Assembly) is { } extension)
        {
            app.RemovePlugin(extension);
        }

        BuildRows();
        app.Settings.Update(_ => { });      // Expand и Dock перечитывают список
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
