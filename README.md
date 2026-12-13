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

The `Playground` extension (manual testing of Dock signals) is compiled in the Debug configuration only.

## Writing an extension

An extension implements `IExtension` (`Extensions/IExtension.cs`):

- `CreateExpandView()` returns the full view shown in the Expand panel.
- `CreateDockView()` (optional) and `HasAmbient` make it a candidate for the Dock's ambient view.
  `HasAmbient` may change at runtime: raise `AmbientChanged`, and use `AmbientGrace` to keep the
  view for a moment when the source drops briefly.
- `IExtensionHost.IsAmbientActive` tells the extension that its view is in the Dock right now,
  so it can skip signals that would only repeat what the Dock already shows.
- `Initialize(IExtensionHost host)` gives access to the signal sink, the Expand state and the enabled state.
- `MaxPriority` caps the priority of the signals it can send.

Register it in `Extensions/ExtensionRegistry.cs`. See `Extensions/Music` for a compact example.

## Settings location

Settings are stored in `settings.json` in the app's local data folder. A broken file is moved to
`settings.json.bak` and the app starts with defaults.
