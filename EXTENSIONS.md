# Writing an extension

An extension implements `IExtension` (`Extensions/IExtension.cs`) and usually keeps its logic in a
controller derived from `ExtensionController`. Register it in `Extensions/ExtensionRegistry.cs`.
See `Extensions/Music` for an example. The `Playground` extension (Debug only) tests signals and failures.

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

## Logging and failures

- Never write to the app log. Use `throttleKey` for repeating messages (at most one a minute per key).
- Never log track titles, container names or other user data.
- If `Initialize`, `HasAmbient`, `AmbientGrace`, `CreateDockView`, `EnabledChanged` or
  `ExpandShowingChanged` throws, the extension is quarantined until restart. If `CreateExpandView`,
  `MaxPriority` or `OnClick` throws, the error is logged and it keeps working.
- The host can't catch errors in your own timers, `async void` or WinRT events: catch and log them.
- Logs rotate at 1 MB (3 files). Settings → About opens them.
