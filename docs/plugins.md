# Плагины

Зависят только от `Abstractions`. Неявный контракт: стили из `App.xaml`; состояния `Normal`/`Compact` у Dock view.

## Файлы
Music:
- `Plugins/Music/Extension.cs`, `Plugins/Music/Controller.cs`
- `Plugins/Music/MediaSessionItem.cs`, `Plugins/Music/TrackSignals.cs`
- `Plugins/Music/Views/DockView.xaml`, `Plugins/Music/Views/DockView.xaml.cs`
- `Plugins/Music/Views/ExpandView.xaml`, `Plugins/Music/Views/ExpandView.xaml.cs`, `Plugins/Music/Views/MusicLook.cs`
- `Plugins/Music/Music.csproj`, `Plugins/Music/manifest.json`, `Plugins/Music/Assets/icon.svg`

Docker:
- `Plugins/Docker/Extension.cs`, `Plugins/Docker/Controller.cs`
- `Plugins/Docker/Controller.Connection.cs`, `Plugins/Docker/Controller.Actions.cs`
- `Plugins/Docker/Engine/DockerCli.cs`, `Plugins/Docker/Engine/DockerClient.cs`
- `Plugins/Docker/Engine/DockerEndpoint.cs`, `Plugins/Docker/Engine/DialStdioStream.cs`
- `Plugins/Docker/Items/ContainerGroups.cs`, `Plugins/Docker/Items/ContainerItem.cs`, `Plugins/Docker/Items/ProjectItem.cs`
- `Plugins/Docker/CrashSignals.cs`
- `Plugins/Docker/Views/DockView.xaml`, `Plugins/Docker/Views/DockView.xaml.cs`
- `Plugins/Docker/Views/ExpandView.xaml`, `Plugins/Docker/Views/ExpandView.xaml.cs`
- `Plugins/Docker/Docker.csproj`, `Plugins/Docker/manifest.json`, `Plugins/Docker/Assets/icon.svg`

Пример:
- `Plugins/HelloExtension/HelloExtension.cs`, `Plugins/HelloExtension/View.xaml`
- `Plugins/HelloExtension/HelloExtension.csproj`, `Plugins/HelloExtension/manifest.json`

## Music
- Системные медиасессии Windows; колбэки переносятся на UI-поток; устаревшие загрузки отсекаются по номеру версии.
- `HasAmbient` = есть сессия, grace 3 с. Сигнал о треке не шлётся, пока Music в Ambient.
- Таймер позиции работает только при видимом Expand и проигрывании.

## Docker
- Локальный pipe напрямую, иначе `docker system dial-stdio`. Опрос 3 с, CPU/память только при открытом Expand.
- Context перечитывается раз в 10 с; повтор для удалённого 15 с.
- `MaxPriority` High, grace 20 с. Остановки из приложения помечаются `ExpectStop` и падениями не считаются.

## Известные проблемы
- Виды Docker берут иконку по пути `Extensions/Docker/...`: из пользовательской папки будет запасной глиф.
- `Controller.Actions.cs` пишет имя контейнера в лог ошибки, хотя `EXTENSIONS.md` это запрещает.

## Также проверить
`NotificationHub`, `ExtensionHost`, стили `App.xaml`, `build-plugin.ps1`.
