# Приложение: запуск, настройки, платформа

## Файлы
Запуск:
- `App.xaml`: общие стили; `App.xaml.cs`: композиция, shutdown, restart

Платформа:
- `Common/AppInfo.cs`, `Common/AppPaths.cs`
- `Services/Logging/AppLog.cs`, `Services/Logging/LogFile.cs`, `Services/Logging/LogLauncher.cs`
- `Services/StartupService.cs`

Настройки:
- `Services/Settings/SettingsService.cs`, `Services/Settings/AppSettings.cs`
- `UI/ThemeHelper.cs`
- `UI/Settings/SettingsWindow.xaml`, `UI/Settings/SettingsWindow.xaml.cs`
- `UI/Settings/Pages/GeneralPage.xaml`, `UI/Settings/Pages/GeneralPage.xaml.cs`
- `UI/Settings/Pages/AppearancePage.xaml`, `UI/Settings/Pages/AppearancePage.xaml.cs`
- `UI/Settings/Pages/AboutPage.xaml`, `UI/Settings/Pages/AboutPage.xaml.cs`
- `UI/Settings/Pages/ExtensionsPage.xaml`, `UI/Settings/Pages/ExtensionsPage.xaml.cs`
- `UI/Settings/Pages/ExtensionRow.cs`, `UI/Settings/Pages/PluginStub.cs`

## Инварианты
- Порядок запуска: `PluginStore.ApplyPending` → `Scan` → Settings → реестр расширений (только включённые) → Runtime → Ambient → Hub → WindowManager → `Connect` → трей → `WindowManager.Initialize`.
- `settings.json` в LocalAppData\DesktopIsland (путь не менять), версия схемы 1; файл новее не перезаписывается; битый → `.bak`; запись через tmp; неизвестные Id не удаляются; `Removed` хранит настройки удалённых с данными; порядок записей = приоритет.
- Автозапуск хранит Windows, не настройки (MSIX: StartupTask, unpackaged: HKCU Run).
- Мьютекс `DesktopIsland.SingleInstance` нужен и установщику; при Restart освобождается.
- Логи: 1 МБ, 3 файла, throttle 1/мин; плагины пишут только через `host.Log`.
- Тема действует на Expand и Settings, Dock следует Windows.
- Пути и API, зависящие от package identity, проверять в обоих режимах.

## Известные проблемы
- Включение плагинов оркестрируется в code-behind `ExtensionsPage`.
- `App.Instance` используется как service locator.

## Также проверить
Всех подписчиков `Settings.Changed`; пути удаления в `installer/setup.iss`.
