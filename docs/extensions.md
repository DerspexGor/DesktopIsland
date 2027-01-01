# Расширения: SDK, runtime, пакеты

## Файлы
SDK (всё, что видит плагин):
- `Abstractions/DesktopIsland.Abstractions.csproj`
- `Abstractions/IExtension.cs`, `Abstractions/IExtensionHost.cs`
- `Abstractions/DockNotification.cs`, `Abstractions/INotificationSink.cs`
- `Abstractions/ILogger.cs`, `Abstractions/NullLogger.cs`
- `Abstractions/ExtensionController.cs`, `Abstractions/ObservableBase.cs`
- `Abstractions/ExtensionIcon.cs`, `Abstractions/Glyphs.cs`
- `EXTENSIONS.md`: гайд для авторов

Runtime:
- `Extensions/ExtensionRegistry.cs`: создание, проверка Id
- `Services/Extensions/ExtensionRuntime.cs`: сбои, карантин, хосты
- `Services/Notifications/ExtensionHost.cs`: реализация `IExtensionHost`

Пакеты:
- `Services/Extensions/PluginStore.cs`: поиск, активация, ZIP, загрузка DLL
- `Services/Extensions/PackageCheck.cs`: версии, архитектура и зависимости пакета без загрузки кода
- `Services/Extensions/ExtensionOperations.cs`: журнал `operations.json`, `.pending`, `.backup`, удаление
- `Services/Extensions/PluginXamlResources.cs`: XBF и metadata провайдеры
- `Services/Extensions/ExtensionManifest.cs`, `Services/Extensions/SemVer.cs`: единственный разбор manifest и правило Id
- `Tests/Extensions/Extensions.Tests.csproj`, `Tests/Extensions/Program.cs`: `dotnet run --project Tests/Extensions`

Тестовый стенд (только Debug):
- `Extensions/Playground/Extension.cs`, `Extensions/Playground/Controller.cs`
- `Extensions/Playground/Views/ExpandView.xaml`, `Extensions/Playground/Views/ExpandView.xaml.cs`
- `Extensions/Playground/Assets/icon.svg`

## Инварианты
- `IExtension`/`IExtensionHost` без обсуждения не менять.
- `Post`/`Withdraw` можно звать из любого потока; Key получает префикс `{id}:`; приоритет режется по `MaxPriority`.
- Сигналы отбрасываются, если расширение или Signals выключены либо открыт его Expand.
- Карантин (`MarkFailed`): `Initialize`, `HasAmbient`, `AmbientGrace`, `CreateDockView`, `EnabledChanged`, `ExpandShowingChanged`.
- Только лог (`ReportError`): `CreateExpandView`, `MaxPriority`, `OnClick`.
- `AddPlugin`: `Settings.Ensure` → список → `Ambient.Add` → `Connect`. После смены состава: `Settings.Update` (обновляет Expand и Dock).
- Bundled `<app>\Extensions` доверенные и приоритетнее `%USERPROFILE%\DesktopIsland\Extensions`.
- Включённость в `settings.json`, выключенные не загружаются. Доверие (`plugins.json`) привязано к хэшу всех файлов папки; без него внешнее выключено. Состояния: Enabled, Disabled, Incompatible, Error. `apiVersion` = 1, имя папки = Id, один `IExtension` на DLL.
- DLL не выгружается: замена только после перезапуска. Имена сборок плагинов уникальны.
- `ExtensionManifest`/`SemVer`/`PackageCheck` держать без WinUI: тесты компилируют их напрямую.

- Установка ZIP: `PreparePackage` (staging, проверки) → подтверждение → `Commit`; загруженное не обновляется до перезапуска.

- Изменения файлов только через `ExtensionOperations`; операции для загруженных выполняются при запуске до `Scan`. Данные: `IExtensionHost.DataDirectory` (`data\<id>`), удаляется только при полном удалении.

## Известные проблемы
- `PluginXamlResources` использует reflection во внутренности WinUI: проверять при обновлении SDK.

## Также проверить
Подписчиков в `AmbientService`, `DockWindow`, `ExpandWindow`, `ExtensionsPage`; все плагины; `EXTENSIONS.md`.
