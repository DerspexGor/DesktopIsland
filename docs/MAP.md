# DesktopIsland: карта

Порядок работы: найти задачу здесь → открыть один документ → только нужные файлы. «Также проверить» читать, если меняется поведение на границе.

| Задача | Документ | Блоки |
|---|---|---|
| Контракт, жизненный цикл расширений, manifest, ZIP, активация | [extensions.md](extensions.md) | SDK, runtime, пакеты |
| Signals, Ambient, Dock, Expand, таскбар, трей | [shell.md](shell.md) | арбитраж, оболочка |
| Настройки, Settings UI, запуск приложения, логи, пути, тема | [app.md](app.md) | настройки, платформа |
| Music, Docker, HelloExtension | [plugins.md](plugins.md) | плагины |
| Сборка, установщик, версии, релиз | [release.md](release.md) | дистрибуция |

Каждый файл репозитория перечислен ровно в одном документе (основной владелец), в разделе «Файлы».

## Файлы на стыке блоков

| Файл | Владелец | Также затрагивает |
|---|---|---|
| `App.xaml.cs` | app | extensions (`Connect`, `AddPlugin`, `RemovePlugin`), shell (порядок запуска, трей) |
| `App.xaml` | app | plugins (стили по `StaticResource`), shell |
| `Services/Notifications/ExtensionHost.cs` | extensions | shell (политика сигналов) |
| `Services/Notifications/NotificationHub.cs` | shell | extensions (`DockNotification`) |
| `Services/Ambient/AmbientService.cs` | shell | extensions (`HasAmbient`, карантин), app (порядок, `ShowInDock`) |
| `UI/Dock/DockWindow.xaml.cs` | shell | extensions (`CreateDockView`), plugins (состояния `Normal`/`Compact`) |
| `UI/Expand/ExpandWindow.xaml.cs` | shell | extensions (`CreateExpandView`) |
| `Services/Windowing/WindowManager.cs` | shell | extensions (`ExpandStateChanged`), app (`AutoHide`) |
| `Services/Settings/SettingsService.cs`, `AppSettings.cs` | app | extensions, shell (подписчики `Changed`) |
| `UI/Settings/Pages/ExtensionsPage.xaml(.cs)` | app | extensions (активация, ZIP, `PluginStore`) |
| `UI/Settings/Pages/ExtensionRow.cs`, `PluginStub.cs` | app | extensions |
| `Services/Extensions/PluginStore.cs` | extensions | release (раскладка `Extensions/<id>`) |
| `Services/Extensions/PluginXamlResources.cs` | extensions | app (`Attach` до `InitializeComponent`), plugins |
| `Services/Extensions/ExtensionManifest.cs`, `SemVer.cs` | extensions | `Tests/Extensions` подключает их ссылкой |
| `Abstractions/ExtensionIcon.cs`, `Glyphs.cs` | extensions | shell, app, plugins |
| `Abstractions/ObservableBase.cs` | extensions | app (`ExtensionRow`), plugins |
| `Common/AppPaths.cs` | app | extensions (`plugins.json`), release (uninstall) |
| `Common/AppInfo.cs` | app | release (версия, packaged/unpackaged) |
| `Services/StartupService.cs` | app | release (`TaskId` в appxmanifest, ключ Run в `setup.iss`) |
| `Plugins/*/manifest.json`, `*.csproj` | plugins | extensions, release |
| `build-plugin.ps1` | release | extensions, plugins |
| `DesktopIsland.csproj` | release | extensions (Playground только Debug) |
| `EXTENSIONS.md` | extensions | plugins (правила для авторов) |
