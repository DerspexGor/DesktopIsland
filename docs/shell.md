# Оболочка: Signals, Ambient, окна, трей

## Файлы
Арбитраж:
- `Services/Notifications/NotificationHub.cs`: Signals, только логика
- `Services/Ambient/AmbientService.cs`: выбор Ambient

Окна:
- `UI/Dock/DockWindow.xaml`, `UI/Dock/DockWindow.xaml.cs`
- `UI/Expand/ExpandWindow.xaml`, `UI/Expand/ExpandWindow.xaml.cs`
- `UI/IslandLayout.cs`: размеры; `Common/VisualTreeUtil.cs`
- `Services/Windowing/WindowManager.cs`: видимость Dock, Expand, Settings
- `Services/Windowing/WindowManager.Layout.cs`: слежение за таскбаром
- `Services/Windowing/WindowHelper.Taskbar.cs`: встраивание и позиция
- `Services/Windowing/WindowHelper.Widgets.cs`: UI Automation
- `Services/Windowing/WindowHelper.Layout.cs`, `Services/Windowing/WindowHelper.Overlay.cs`, `Services/Windowing/WindowHelper.Native.cs`
- `Services/TrayIconService.cs`

## Инварианты
- Hub (UI-поток): очередь 5, по умолчанию 5 с; `Persistent` ниже High → Transient 10 с; тот же Key заменяет; равный приоритет не вытесняет; `Low` отбрасывается при занятом Dock; hover ставит таймер на паузу.
- Ambient: первое по порядку настроек включённое расширение с `HasAmbient` (с учётом grace) и `ShowInDock`.
- Видимость Dock решается только в `WindowManager.Reconcile`: ручной Hide > AutoHide выкл. > есть контент. Задержка скрытия 1,5 с, на старте 5 с.
- `ShowExpand` ничего не делает при скрытом Dock.
- Трей создаётся до встраивания Dock (Windows 10).
- `ConfigureOverlay`: параметры рамки не менять (комментарий в коде).
- Стиль окна менять до `SetParent`.
- Start по центру → Dock слева, Start слева или Windows 10 → справа. Вертикальная панель: Dock скрыт.
- Виды кэшируются по расширению; высота Dock < 38 → состояние `Compact`.
- Диагностика: `DI_DOCK=nobackdrop|noembed`.

## Известные проблемы
- `DockWindow` не убирает из кэша виды удалённых расширений.
- `IslandLayout.DockLeft` и `DockGap` не используются.

## Также проверить
Windows 10 и 11, перезапуск Explorer; сигналы Music и Docker; `DockSettings`.
