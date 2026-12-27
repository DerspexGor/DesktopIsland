# Writing an extension

An extension implements `IExtension` (`Abstractions/IExtension.cs`). `Abstractions` is the supported
contract shared by DesktopIsland and extensions. The built-in extensions in `Extensions/Music` and
`Extensions/Docker` are registered in `Extensions/ExtensionRegistry.cs`; third-party extensions are
loaded from `%USERPROFILE%/DesktopIsland/Extensions` and do not need to be added to that registry.
`Plugins/HelloExtension` is a separate project in this repository and solution. `Extensions/Playground`
is a Debug-only host test extension for signals and failures, not an external-plugin template.

## Repository and project layout

Keep the core application, shared `Abstractions` contract, and first-party extensions in this repository.
Each extension stays a separate project under `Plugins/` and is listed in `DesktopIsland.slnx`, so it can
be built and tested independently while sharing the same API version:

```text
DesktopIsland/
  Abstractions/                       # shared extension API
  Extensions/                         # built-in extensions
  Plugins/
    HelloExtension/                   # separate project, same Git repository
```

`DesktopIsland.csproj` excludes `Plugins/` from its source globs, so plugin code is not compiled into the
host executable. The plugin project references `Abstractions` and builds independently. Package its output
DLL, `manifest.json`, and any required assets together for distribution. The host discovers installed
extension folders under `%USERPROFILE%/DesktopIsland/Extensions`; the project manifest is at
`Plugins/HelloExtension/manifest.json`.

When an extension later needs independent ownership or releases, it can move to its own repository. For
independent builds, publish `DesktopIsland.Abstractions` as a versioned NuGet package and reference it from
the extension rather than relying on a relative project path.

## IExtension

- `Id`: `a-z`, `0-9`, `-`, up to 32 characters, not starting with `-`, unique. Names the log file and
  settings entry and prefixes signal keys. Invalid or duplicate Ids are skipped and logged.
- `Name`, `Icon` (Segoe Fluent Icons glyph): shown in Expand and Settings.
- `IconPath`: optional SVG in `Extensions/<Name>/Assets`, plain `path` elements only, drawn in the text
  color. `Icon` is the fallback.
- `CreateExpandView()`: the full view in the Expand panel.
- `CreateDockView()`, `SupportsAmbient`, `HasAmbient`: optional Dock view. Raise `AmbientChanged` on the
  UI thread; `AmbientGrace` keeps the view when the source drops briefly.
- `MaxPriority`: cap for signal priority.
- `Initialize(IExtensionHost host)`: called for every created extension, including disabled ones.
  Check `host.IsEnabled` before doing any work.

## IExtensionHost

- `Log`: the extension's logger (`ext-<id>.log`).
- `Notifications`: `Post`, `Withdraw`, `WithdrawAll`, callable from any thread.
- `IsEnabled`, `EnabledChanged`: start and stop work.
- `IsExpandShowing`, `ExpandShowingChanged`: collect heavy data only while visible. Own signals are not
  shown while Expand is open, and opening it withdraws persistent ones.
- `IsAmbientActive`: skip signals that only repeat the Dock view.
- `OpenExpand()`.

## Signals

A persistent signal needs `High` priority or above, lower ones are shown as transient. The same `Key`
replaces the previous signal. A click runs `OnClick` or opens Expand.

## ExtensionController

The host is provided once through `Attach(host)`, which gives `Log`, `Host`, `Notifications`,
`IsAttached` and `IsDisposed`. Use `OnAttached()` to subscribe and start, `OnDispose()` to unsubscribe
and release (safe even if `OnAttached()` failed halfway). Call `Attach` from `Initialize`, and dispose
the controller from the extension's `Dispose`. A disposed controller cannot be attached again.

`ExtensionController` is an application-side helper in `Extensions/`; it is not part of the shared
`Abstractions` contract. Third-party extensions should implement their own controller/helper or bring
one in their own project rather than depending on the application's internal implementation.

## Logging and failures

- Never write to the app log. Use `throttleKey` for repeating messages (at most one a minute per key).
- Never log track titles, container names or other user data.
- If `Initialize`, `HasAmbient`, `AmbientGrace`, `CreateDockView`, `EnabledChanged` or
  `ExpandShowingChanged` throws, the extension is quarantined until restart. If `CreateExpandView`,
  `MaxPriority` or `OnClick` throws, the error is logged and it keeps working.
- The host can't catch errors in your own timers, `async void` or WinRT events: catch and log them.
- Logs rotate at 1 MB (3 files). Settings → About opens them.
