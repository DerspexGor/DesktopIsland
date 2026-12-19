# DesktopIsland

A small widget that lives **inside the Windows taskbar** and expands into a panel on click.
Think of it as a dynamic island for the desktop: it shows what matters right now
(the current track, a crashed container) and gets out of the way when it doesn't.

Built with WinUI 3 and the Windows App SDK.

## Features

- **Dock** embedded in the taskbar. It shows the ambient view of one extension and temporarily
  switches to a notification when an extension has something to say. The Dock can hide itself
  when there is nothing to show (Settings → General → Hide Dock when idle).
- **Expand** panel opens from the Dock and hosts the full view of each extension.
- **Signals**: notifications from any extension, with priorities, transient or persistent
  mode, a queue, and a `+N` badge for the rest.
- **Settings**: start with Windows, enable/disable extensions, reorder them by drag and drop,
  mute signals per extension. Changes apply instantly, no restart.
- **Tray icon** to show/hide the Dock, open Settings, or exit.

### Extensions

| Extension | What it does |
|-----------|--------------|
| **Music** | Shows the current track and cover from any player that supports Windows media controls. Play/pause, previous/next, stop, and a signal when the track changes. |
| **Docker** | Lists containers grouped by Compose project, with status, CPU and memory. Start/stop a container or a whole project, and get a signal when a container crashes (stops you triggered yourself are ignored). Works with the active Docker context (a local engine reachable through a named pipe) and requires the Docker CLI. Starting and stopping Docker Desktop is available when Desktop is the active engine. |

The order of extensions in Settings is their priority: the first enabled extension that currently
has something to show becomes the Dock's ambient view. Music has something to show while a media
session exists (a paused player counts). Docker has something to show while the engine is running,
starting or stopping, or Docker Desktop is paused; when the engine goes away the Dock keeps it for
20 seconds before switching. With Hide Dock when idle on, the Dock hides 1.5 seconds after the last
thing to show disappears and returns on its own. Hide Dock from the tray keeps it hidden regardless.

An extension that fails (for example, throws while creating its Dock view) is excluded until the
app is restarted: it disappears from the Dock and Expand and is marked **Failed** in Settings.
The details are in its log file.

## Requirements

- Windows 10 (1809) or later, x64
- A horizontal taskbar. Vertical taskbars are not supported yet.
- The Dock is placed on the primary taskbar only.
- Docker CLI in PATH (for the Docker extension)

## Installation

Installation instructions will appear here once the first release is published.

## Building from source

Prerequisites:

- Visual Studio 2022 or later with the **WinUI application development** workload
- .NET 10 SDK
- Windows 10 SDK 10.0.26100

Open `DesktopIsland.slnx`, select the `x64` platform, and pick a launch profile:

- **DesktopIsland (Package)** runs the MSIX build with package identity. Start with Windows works only here.
- **DesktopIsland (Unpackaged)** runs the plain executable.

The `Playground` extension (manual testing of Dock signals and extension failures) is compiled in the Debug configuration only.

## Writing an extension

An extension implements `IExtension` (`Extensions/IExtension.cs`) and usually keeps its state
and logic in a controller derived from `ExtensionController` (`Extensions/ExtensionController.cs`).
Register the extension in `Extensions/ExtensionRegistry.cs`. See `Extensions/Music` for an example.

### IExtension

- `Id` is a lowercase identifier: `a-z`, `0-9` and `-`, up to 32 characters, not starting with `-`,
  unique. It names the extension's log file and settings entry and prefixes its signal keys.
  An extension with an invalid or duplicate Id is skipped, and the reason is written to the app log.
- `CreateExpandView()` returns the full view shown in the Expand panel.
- `CreateDockView()` (optional), `SupportsAmbient` and `HasAmbient` make it a candidate for the Dock's
  ambient view. `HasAmbient` may change at runtime: raise `AmbientChanged` (on the UI thread), and use
  `AmbientGrace` to keep the view for a moment when the source drops briefly.
- `MaxPriority` caps the priority of the signals it can send.
- `Initialize(IExtensionHost host)` is called once for every created extension, including disabled ones.
  Check `host.IsEnabled` before doing any work.

### IExtensionHost

What the extension knows about the app:

- `Log`: the extension's own logger (`ext-<id>.log`).
- `Notifications`: `Post`, `Withdraw`, `WithdrawAll`. Callable from any thread.
- `IsEnabled` and `EnabledChanged`: start and stop work when the user turns the extension on or off.
- `IsExpandShowing` and `ExpandShowingChanged`: collect heavy data only while Expand is visible.
  When Expand opens, the host has already withdrawn the extension's persistent signals.
- `IsAmbientActive`: the extension's view is in the Dock now, so a signal that only repeats it can be skipped.
- `OpenExpand()`.

### ExtensionController

Base class for the controller. The host provides everything once through `Attach(host)`:

- `Log`, `Host`, `Notifications`, `IsAttached`, `IsDisposed`;
- `OnAttached()`: subscribe to host events and start work if `Host.IsEnabled`;
- `OnDispose()`: unsubscribe, cancel timers and polling, release resources. It must be safe to call
  even if `OnAttached()` failed halfway.

`Attach` must be called from `IExtension.Initialize`, and the extension must call `Dispose` on the
controller from its own `Dispose` (implement `IDisposable`). A disposed controller cannot be attached again.

### Logging and failures

- Use `Log` (the host's logger) and never write to the app log. Pass `throttleKey` to `Warn` / `Error`
  for messages that can repeat: such messages are written at most once a minute per key.
- Never log track titles, container names or other user data.
- The host guards its calls into the extension. If `Initialize`, `HasAmbient`, `AmbientGrace`,
  `CreateDockView`, `EnabledChanged` or `ExpandShowingChanged` throws, the extension is quarantined:
  it is disposed, stops receiving host events and can no longer post signals. If `CreateExpandView`,
  `MaxPriority` or a signal's `OnClick` throws, the error is logged and the extension keeps working.
- The host cannot catch errors in the extension's own code (timers, `async void`, WinRT events):
  catch and log them yourself.

## Logs

The app writes `desktopisland.log`, and every extension writes its own `ext-<id>.log`. Files rotate at
1 MB (3 files are kept), and repeating messages are throttled. Packaged builds write to the package's
LocalState folder, unpackaged builds to `%LOCALAPPDATA%\DesktopIsland\logs`. Settings → About shows the
folder and can open the app log.

## Settings location

Settings are stored in `settings.json` in the app's local data folder. A broken file is moved to
`settings.json.bak` and the app starts with defaults.# DesktopIsland

A small widget that lives **inside the Windows taskbar** and expands into a panel on click.
Think of it as a dynamic island for the desktop: it shows what matters right now
(the current track, a crashed container) and gets out of the way when it doesn't.

Built with WinUI 3 and the Windows App SDK.

## Features

- **Dock** embedded in the taskbar. It shows the ambient view of one extension and temporarily
  switches to a notification when an extension has something to say. The Dock can hide itself
  when there is nothing to show (Settings → General → Hide Dock when idle).
- **Expand** panel opens from the Dock and hosts the full view of each extension.
- **Signals**: notifications from any extension, with priorities, transient or persistent
  mode, a queue, and a `+N` badge for the rest.
- **Settings**: start with Windows, enable/disable extensions, reorder them by drag and drop,
  mute signals per extension. Changes apply instantly, no restart.
- **Tray icon** to show/hide the Dock, open Settings, or exit.

### Extensions

| Extension | What it does |
|-----------|--------------|
| **Music** | Shows the current track and cover from any player that supports Windows media controls. Play/pause, previous/next, stop, and a signal when the track changes. |
| **Docker** | Lists containers grouped by Compose project, with status, CPU and memory. Start/stop a container or a whole project, and get a signal when a container crashes (stops you triggered yourself are ignored). Works with the active Docker context (a local engine reachable through a named pipe) and requires the Docker CLI. Starting and stopping Docker Desktop is available when Desktop is the active engine. |

The order of extensions in Settings is their priority: the first enabled extension that currently
has something to show becomes the Dock's ambient view. Music has something to show while a media
session exists (a paused player counts). Docker has something to show while the engine is running,
starting or stopping, or Docker Desktop is paused; when the engine goes away the Dock keeps it for
20 seconds before switching. With Hide Dock when idle on, the Dock hides 1.5 seconds after the last
thing to show disappears and returns on its own. Hide Dock from the tray keeps it hidden regardless.

An extension that fails (for example, throws while creating its Dock view) is excluded until the
app is restarted: it disappears from the Dock and Expand and is marked **Failed** in Settings.
The details are in its log file.

## Requirements

- Windows 10 (1809) or later, x64
- A horizontal taskbar. Vertical taskbars are not supported yet.
- The Dock is placed on the primary taskbar only.
- Docker CLI in PATH (for the Docker extension)

## Installation

Installation instructions will appear here once the first release is published.

## Building from source

Prerequisites:

- Visual Studio 2022 or later with the **WinUI application development** workload
- .NET 10 SDK
- Windows 10 SDK 10.0.26100

Open `DesktopIsland.slnx`, select the `x64` platform, and pick a launch profile:

- **DesktopIsland (Package)** runs the MSIX build with package identity. Start with Windows works only here.
- **DesktopIsland (Unpackaged)** runs the plain executable.

The `Playground` extension (manual testing of Dock signals and extension failures) is compiled in the Debug configuration only.

## Writing an extension

An extension implements `IExtension` (`Extensions/IExtension.cs`) and usually keeps its state
and logic in a controller derived from `ExtensionController` (`Extensions/ExtensionController.cs`).
Register the extension in `Extensions/ExtensionRegistry.cs`. See `Extensions/Music` for an example.

### IExtension

- `Id` is a lowercase identifier: `a-z`, `0-9` and `-`, up to 32 characters, not starting with `-`,
  unique. It names the extension's log file and settings entry and prefixes its signal keys.
  An extension with an invalid or duplicate Id is skipped, and the reason is written to the app log.
- `CreateExpandView()` returns the full view shown in the Expand panel.
- `CreateDockView()` (optional), `SupportsAmbient` and `HasAmbient` make it a candidate for the Dock's
  ambient view. `HasAmbient` may change at runtime: raise `AmbientChanged` (on the UI thread), and use
  `AmbientGrace` to keep the view for a moment when the source drops briefly.
- `MaxPriority` caps the priority of the signals it can send.
- `Initialize(IExtensionHost host)` is called once for every created extension, including disabled ones.
  Check `host.IsEnabled` before doing any work.

### IExtensionHost

What the extension knows about the app:

- `Log`: the extension's own logger (`ext-<id>.log`).
- `Notifications`: `Post`, `Withdraw`, `WithdrawAll`. Callable from any thread.
- `IsEnabled` and `EnabledChanged`: start and stop work when the user turns the extension on or off.
- `IsExpandShowing` and `ExpandShowingChanged`: collect heavy data only while Expand is visible.
  When Expand opens, the host has already withdrawn the extension's persistent signals.
- `IsAmbientActive`: the extension's view is in the Dock now, so a signal that only repeats it can be skipped.
- `OpenExpand()`.

### ExtensionController

Base class for the controller. The host provides everything once through `Attach(host)`:

- `Log`, `Host`, `Notifications`, `IsAttached`, `IsDisposed`;
- `OnAttached()`: subscribe to host events and start work if `Host.IsEnabled`;
- `OnDispose()`: unsubscribe, cancel timers and polling, release resources. It must be safe to call
  even if `OnAttached()` failed halfway.

`Attach` must be called from `IExtension.Initialize`, and the extension must call `Dispose` on the
controller from its own `Dispose` (implement `IDisposable`). A disposed controller cannot be attached again.

### Logging and failures

- Use `Log` (the host's logger) and never write to the app log. Pass `throttleKey` to `Warn` / `Error`
  for messages that can repeat: such messages are written at most once a minute per key.
- Never log track titles, container names or other user data.
- The host guards its calls into the extension. If `Initialize`, `HasAmbient`, `AmbientGrace`,
  `CreateDockView`, `EnabledChanged` or `ExpandShowingChanged` throws, the extension is quarantined:
  it is disposed, stops receiving host events and can no longer post signals. If `CreateExpandView`,
  `MaxPriority` or a signal's `OnClick` throws, the error is logged and the extension keeps working.
- The host cannot catch errors in the extension's own code (timers, `async void`, WinRT events):
  catch and log them yourself.

## Logs

The app writes `desktopisland.log`, and every extension writes its own `ext-<id>.log`. Files rotate at
1 MB (3 files are kept), and repeating messages are throttled. Packaged builds write to the package's
LocalState folder, unpackaged builds to `%LOCALAPPDATA%\DesktopIsland\logs`. Settings → About shows the
folder and can open the app log.

## Settings location

Settings are stored in `settings.json` in the app's local data folder. A broken file is moved to
`settings.json.bak` and the app starts with defaults.
