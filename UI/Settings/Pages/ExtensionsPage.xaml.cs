using DesktopIsland.Extensions;
using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using System.Collections.ObjectModel;
using Windows.ApplicationModel.DataTransfer;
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
                var plugin = row.Plugin!;
                var error = PluginStore.LoadErrors.GetValueOrDefault(plugin.Id);
                string? badge = plugin.Incompatible ? "Incompatible"
                    : plugin.Problem is not null || error is not null ? "Error"
                    : null;

                row.Apply(false, false, false, false, badge,
                    badge is null ? "" : plugin.Incompatible ? "Incompatible" : "Couldn't load",
                    plugin.Problem ?? error ?? "");
                continue;
            }

            var extensionSettings = settings.For(row.Extension.Id);
            var failure = App.Instance.Runtime.GetFailure(row.Extension);

            row.Apply(
                extensionSettings.Enabled,
                extensionSettings.Signals,
                extensionSettings.ShowInDock,
                ReferenceEquals(row.Extension, ambient),
                failure is null ? null : "Error",
                failure is null ? "" : $"Failed in {failure.Where} at {failure.Time:HH:mm:ss}",
                failure?.Message ?? "");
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

        // Выключенные сохраняют своё место в порядке
        var known = App.Instance.Settings.Current.Extensions.Select(s => s.Id).ToHashSet();

        var ids = Rows
            .Where(r => known.Contains(r.Extension.Id))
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

        var pending = PluginStore.Operations.All.ToDictionary(o => o.Id);

        ExtensionRow CreateRow(IExtension extension, PluginInfo? plugin) => new(extension)
        {
            Plugin = plugin,
            Pending = pending.GetValueOrDefault(extension.Id),
            Backups = plugin is null ? [] : PluginStore.Operations.Backups(plugin.Id)
        };

        foreach (var extension in connected)
        {
            bool isPlugin = extension.GetType().Assembly != typeof(App).Assembly;
            Rows.Add(CreateRow(extension, isPlugin ? plugins.FirstOrDefault(p => p.Id == extension.Id) : null));
        }

        foreach (var plugin in plugins.Where(p => !connected.Any(e => e.Id == p.Id)))
            Rows.Add(CreateRow(new PluginStub(plugin), plugin));

        foreach (var row in Rows)
            row.ToggleRequested = OnToggleRequested;

        foreach (var row in Rows)
            row.IsExpanded = expanded.Contains(row.Extension.Id);

        Sync();
        ShowFooter(restartNeeded: PluginStore.Operations.All.Count > 0 || Rows.Any(r => r.Plugin is { } p && PluginStore.NeedsRestart(p)));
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
                Message = "Changes to loaded extensions finish after a restart.",
                ActionButton = restart
            });
        }

        // Удалённые с сохранением данных: карточек у них нет
        foreach (string id in PluginStore.Operations.RemovedWithBackups())
        {
            var restore = new Button { Content = $"Restore removed: {id}" };
            restore.Click += (_, _) => ShowBackups(restore, id, PluginStore.Operations.Backups(id));
            PluginList.Children.Add(restore);
        }

        var install = new Button { Content = "Install .zip" };
        install.Click += OnInstallPluginClick;
        PluginList.Children.Add(install);

        var open = new HyperlinkButton { Content = "Open external extensions folder", Padding = new Thickness(0) };
        open.Click += (_, _) => OpenFolder(PluginStore.Root);
        PluginList.Children.Add(open);
    }

    private async void OnInstallPluginClick(object sender, RoutedEventArgs e) => await InstallFromZipAsync(null);

    private async void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ExtensionRow { Plugin: { } plugin } })
            await InstallFromZipAsync(plugin.Id);
    }

    /// <summary>expectedId: обновление из карточки, другой пакет не принимается.</summary>
    private async Task InstallFromZipAsync(string? expectedId)
    {
        LogError.IsOpen = false;

        try
        {
            var picker = new FileOpenPicker { SuggestedStartLocation = PickerLocationId.Downloads };
            picker.FileTypeFilter.Add(".zip");
            WinRT.Interop.InitializeWithWindow.Initialize(picker, App.Instance.WindowManager.SettingsWindowHandle);

            var file = await picker.PickSingleFileAsync();

            if (file is null)
                return;

            using var package = PluginStore.PreparePackage(file.Path);

            if (expectedId is not null && package.Plugin.Id != expectedId)
                throw new InvalidDataException($"The package is '{package.Plugin.Id}', not '{expectedId}'");

            await ApplyPackageAsync(package);
        }
        catch (Exception ex)
        {
            ShowError("Couldn't install extension", ex);
        }

        BuildRows();
    }

    private async Task ApplyPackageAsync(PluginPackage package)
    {
        if (!await ConfirmInstallAsync(package))
            return;

        bool applied = PluginStore.Commit(package);
        App.Instance.Settings.Update(_ => { });
        AppLog.Info($"Extension '{package.Plugin.Id}' {package.Plugin.Version}: {package.Kind} {(applied ? "done" : "pending restart")}");
    }

    /// <summary>true: устанавливать. Та же версия только сообщается.</summary>
    private async Task<bool> ConfirmInstallAsync(PluginPackage package)
    {
        var plugin = package.Plugin;
        const string warning = "This extension runs with your full user rights. Install only code you trust.";

        var (title, button, text) = package.Kind switch
        {
            PackageKind.Same => ($"{plugin.Name} {plugin.Version} is already installed", "", "Nothing was changed."),
            PackageKind.Update => ($"Update {plugin.Name}?", "Update",
                $"{package.InstalledVersion} → {plugin.Version}\n\n{warning}"),
            PackageKind.Downgrade => ($"Downgrade {plugin.Name}?", "Downgrade",
                $"{package.InstalledVersion} → {plugin.Version}. An older version may not read newer data.\n\n{warning}"),
            _ => ($"Install {plugin.Name} {plugin.Version}?", "Install", warning)
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = title,
            Content = text,
            PrimaryButtonText = button,     // пустая строка: кнопки нет
            CloseButtonText = package.Kind == PackageKind.Same ? "OK" : "Cancel",
            DefaultButton = ContentDialogButton.Close
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private async void OnUninstallClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ExtensionRow { Plugin: { } plugin } })
            return;

        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = $"Uninstall {plugin.Name}?",
                Content = "Keep data: settings and data return if you install it again.\n" +
                          "Delete all: removes its data, settings and saved versions. This can't be undone.",
                PrimaryButtonText = "Keep data",
                SecondaryButtonText = "Delete all",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };

            var result = await dialog.ShowAsync();

            if (result == ContentDialogResult.None)
                return;

            bool deleteData = result == ContentDialogResult.Secondary;
            var app = App.Instance;

            if (app.Extensions.FirstOrDefault(x => x.Id == plugin.Id) is { } loaded)
            {
                app.Settings.Update(a => a.Extensions.First(s => s.Id == plugin.Id).Enabled = false);
                app.RemovePlugin(loaded);
            }

            if (PluginStore.Uninstall(plugin, deleteData))
            {
                app.Settings.Forget(plugin.Id, keep: !deleteData);
                PluginStore.Finish(new ExtensionOperation(plugin.Id, OperationKind.Uninstall, plugin.Version, deleteData));
            }

            app.Settings.Update(_ => { });
        }
        catch (Exception ex)
        {
            ShowError("Couldn't uninstall extension", ex);
        }

        BuildRows();
    }

    private void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ExtensionRow { Plugin: { } plugin } row } button)
            ShowBackups(button, plugin.Id, row.Backups);
    }

    private void ShowBackups(FrameworkElement anchor, string id, IReadOnlyList<string> backups)
    {
        var menu = new MenuFlyout();

        foreach (string folder in backups)
        {
            var item = new MenuFlyoutItem { Text = Path.GetFileName(folder) };
            item.Click += async (_, _) => await RestoreAsync(id, folder);
            menu.Items.Add(item);
        }

        menu.ShowAt(anchor);
    }

    private async Task RestoreAsync(string id, string backup)
    {
        LogError.IsOpen = false;

        try
        {
            using var package = PluginStore.PrepareRestore(id, backup);
            await ApplyPackageAsync(package);
        }
        catch (Exception ex)
        {
            ShowError("Couldn't restore the saved version", ex);
        }

        BuildRows();
    }

    private void OnCopyDiagnosticsClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ExtensionRow { Plugin: { } plugin } row })
            return;

        string state = row.StateBadge.Length > 0 ? row.StateBadge : row.Enabled ? "Enabled" : "Disabled";

        string text = string.Join(Environment.NewLine,
            $"DesktopIsland {AppInfo.Version} ({(AppInfo.IsPackaged ? "MSIX" : "unpackaged")}), Windows {Environment.OSVersion.Version}",
            $"Extension: {plugin.Id} {plugin.Version} ({(plugin.Bundled ? "official" : "external")})",
            $"State: {state} {row.PluginBadge}".TrimEnd(),
            $"{row.FailureTitle} {row.FailureMessage}".Trim(),
            $"Folder: {plugin.Folder}");

        // Имя пользователя в путях не должно уходить вместе с отчётом
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

        try
        {
            var data = new DataPackage();
            data.SetText(text);
            Clipboard.SetContent(data);
        }
        catch (Exception ex)
        {
            ShowError("Couldn't copy diagnostics", ex);
        }
    }

    private void OnCancelPendingClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ExtensionRow row })
            return;

        try
        {
            PluginStore.Operations.Cancel(row.Extension.Id);
        }
        catch (Exception ex)
        {
            ShowError("Couldn't cancel", ex);
        }

        BuildRows();
    }

    private void ShowError(string title, Exception ex)
    {
        AppLog.Error(title, ex);
        LogError.Title = title;
        LogError.Message = ex.Message;
        LogError.IsOpen = true;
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

    private bool _toggling;

    private async void OnToggleRequested(ExtensionRow row, bool enable)
    {
        await Task.Yield();     // выйти из setter привязки

        if (_toggling)
        {
            row.ResetToggle();
            return;
        }

        _toggling = true;
        string id = row.Extension.Id;

        try
        {
            var app = App.Instance;

            if (app.Extensions.FirstOrDefault(x => x.Id == id) is { } loaded)
            {
                // Сначала настройка: расширение получает EnabledChanged(false) до Dispose
                app.Settings.Update(a => a.Extensions.First(s => s.Id == id).Enabled = enable);

                // Упавшее остаётся в списке до перезапуска, встроенное в приложение не выгружается
                if (!enable && row.Plugin is not null && !app.Runtime.IsFailed(loaded))
                {
                    app.RemovePlugin(loaded);
                    app.Settings.Update(_ => { });      // Expand и Dock перечитывают список
                    BuildRows();
                }
            }
            else if (enable)
            {
                await EnablePluginAsync(id);
            }
        }
        catch (Exception ex)
        {
            ShowError($"Couldn't change extension '{id}'", ex);
        }
        finally
        {
            _toggling = false;
            row.ResetToggle();
        }
    }

    private async Task EnablePluginAsync(string id)
    {
        var plugin = PluginStore.Scan().FirstOrDefault(p => p.Id == id);

        if (plugin is not { Problem: null })
        {
            BuildRows();
            return;
        }

        bool newTrust = !plugin.Approved;

        if (newTrust)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = $"Enable {plugin.Name}?",
                Content = "This extension runs with your full user rights. Enable only code you trust.",
                PrimaryButtonText = "Enable",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                return;

            // Файлы могли измениться, пока был открыт диалог: подтверждение относится к старым
            if (PluginStore.Scan().FirstOrDefault(p => p.Id == id)?.Hash != plugin.Hash)
            {
                BuildRows();
                return;
            }

            PluginStore.SetApproved(plugin, true);
        }

        var app = App.Instance;

        try
        {
            PluginStore.LoadErrors.Remove(id);
            app.Settings.Ensure(id);
            app.Settings.Update(a => a.Extensions.First(s => s.Id == id).Enabled = true);   // до подключения
            app.AddPlugin(plugin);
        }
        catch (Exception ex)
        {
            AppLog.Error($"Couldn't enable extension '{id}'", ex);
            PluginStore.LoadErrors[id] = ex.Message;

            if (newTrust)
                PluginStore.SetApproved(plugin, false);

            app.Settings.Update(a => a.Extensions.First(s => s.Id == id).Enabled = false);
        }

        app.Settings.Update(_ => { });
        BuildRows();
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
