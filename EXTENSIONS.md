# Writing an extension

An extension implements `IExtension` (`Abstractions/IExtension.cs`). `Abstractions` is the supported
contract shared by DesktopIsland and extensions.

- Official plugins: `Plugins/Music` and `Plugins/Docker`, loaded through `Services/Extensions/PluginStore.cs`.
- External plugins: loaded from `%USERPROFILE%\DesktopIsland\Extensions`, no registration needed.
  `Plugins/HelloExtension` is the example.
- `Extensions/Playground` is a Debug-only host test for signals and failures, not a plugin template.

> An external extension runs with the user's full rights. There is no sandbox.

## External extensions

### Project

Start from `Plugins/HelloExtension`:

- Reference `Abstractions` with `Private="false"`, and the same `Microsoft.WindowsAppSDK` version as the app
  with `ExcludeAssets="runtime"`. Don't ship copies of them next to your DLL.
- NuGet dependencies go next to your DLL (set `CopyLocalLockFileAssemblies` to `true`). All extensions share one
  load context, so two versions of the same library can't be loaded side by side.
- The DLL must export exactly one non-abstract `IExtension` class with a public parameterless constructor.

Projects under `Plugins/` are intentionally not listed in `DesktopIsland.slnx`, so a normal app build does
not build or package extensions. Build and zip one by name from the repository root:

```powershell
.\build-plugin.ps1 -Name Music
.\build-plugin.ps1 -Name Docker
```

The ZIP is written to `artifacts/<Name>.zip` and contains the DLL, PRI, XBF, manifest, and required runtime
files. Generated `.xaml` files are intentionally omitted: they contain compiler-only `x:ConnectionId`
attributes and are not runtime resources. At activation, the host loads the plugin PRI and registers its
XAML metadata provider before constructing plugin views. Open a plugin `.csproj` directly in Visual Studio
when you want to work on that project. Plugin build artifacts under `artifacts/` are excluded from the app
project.

### Folder and manifest

```text
%USERPROFILE%\DesktopIsland\Extensions\
  hello\
    manifest.json
    HelloExtension.dll
    View.xaml          (any other files the extension needs)
```

```json
{
  "id": "hello",
  "name": "Hello",
  "version": "0.1.0",
  "apiVersion": 1,
  "assembly": "HelloExtension.dll"
}
```

All fields are required. **The folder name must equal `id`.**

| Field | Meaning |
| --- | --- |
| `id` | Must equal `IExtension.Id`, otherwise the extension is not loaded. |
| `name` | Shown before the extension is loaded. Afterwards `IExtension.Name` is used. |
| `version` | Shown in Settings only. Versions are not compared. |
| `apiVersion` | Contract version. The only supported value is `1`. |
| `assembly` | DLL file name in the same folder, without a path. |

A folder with a missing or broken manifest, an unsupported `apiVersion` or a missing DLL is skipped, and the
reason is written to `desktopisland.log`.

### Bundled extensions

Extensions in `<app folder>\Extensions\<id>` ship with the installer. They use the same manifest, load without
activation and take precedence over a user folder with the same `id`.

### Install and activate

1. Copy the files into a new folder under `Extensions`. Settings has a link that opens it.
2. Open **Settings → Extensions** (switch to another page and back to rescan).
3. Click **Activate**. No code is loaded before this.

Activation is bound to a hash of **all files** in the folder, including subfolders:

- Any change requires activating again.
- If the DLL is already loaded, the app must be restarted first: a loaded DLL can't be unloaded or replaced.
- **Never write into your own folder** at runtime (settings, cache, logs): it cancels the activation.
  Use a folder such as `%LOCALAPPDATA%\<YourExtension>`.

**Deactivate** stops the extension immediately; its DLL stays in memory until restart.

### Files and icons

The app folder is not your folder. Find your files next to the DLL:

```csharp
string folder = Path.GetDirectoryName(typeof(Extension).Assembly.Location)!;
public string IconPath => Path.Combine(folder, "icon.svg");   // must be an absolute path
```

## IExtension

- `Id`: `a-z`, `0-9`, `-`, up to 32 characters, not starting with `-`, unique. Names the log file and
  settings entry and prefixes signal keys. Invalid or duplicate Ids are skipped and logged.
- `Name`, `Icon` (Segoe Fluent Icons glyph): shown in Expand and Settings.
- `IconPath`: optional SVG with plain `path` elements only, drawn in the text color. `Icon` is the fallback.
  Built-in extensions use a path relative to the app folder.
- `CreateExpandView()`: the full view in the Expand panel.
- `CreateDockView()`, `SupportsAmbient`, `HasAmbient`: optional Dock view. Raise `AmbientChanged` on the
  UI thread; `AmbientGrace` keeps the view when the source drops briefly.
- `MaxPriority`: cap for signal priority.
- `Initialize(IExtensionHost host)`: called for every loaded extension, including disabled ones.
  Check `host.IsEnabled` before doing any work.
- Implement `IDisposable` to stop timers and subscriptions on exit, failure or deactivation.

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

## Shared helpers

`Abstractions` also contains what built-in extensions use, so you don't need to copy it:

- `ObservableBase`: `INotifyPropertyChanged` with `SetProperty`.
- `ExtensionController`: the host is provided once through `Attach(host)`, which gives `Log`, `Host`,
  `Notifications`, `IsAttached` and `IsDisposed`. Use `OnAttached()` to subscribe and start, `OnDispose()` to
  unsubscribe and release (safe even if `OnAttached()` failed halfway). Call `Attach` from `Initialize`, and
  dispose the controller from the extension's `Dispose`. A disposed controller cannot be attached again.
- `NullLogger`.
- `DesktopIsland.UI.ExtensionIcon`: SVG icon in the text color. Give it an absolute path.

App styles can be used with `{StaticResource}`: `SecondaryCaptionStyle`, `PanelTitleStyle`, `CardStyle`,
`IconButtonStyle`, `IconButtonLargeStyle`.

## Logging and failures

- Never write to the app log. Use `throttleKey` for repeating messages (at most one a minute per key).
- Never log track titles, container names or other user data.
- If `Initialize`, `HasAmbient`, `AmbientGrace`, `CreateDockView`, `EnabledChanged` or
  `ExpandShowingChanged` throws, the extension is quarantined until restart. If `CreateExpandView`,
  `MaxPriority` or `OnClick` throws, the error is logged and it keeps working.
- The host can't catch errors in your own timers, `async void` or WinRT events: catch and log them.
- Logs rotate at 1 MB (3 files). Settings → About opens them.
