# DesktopIsland

**Your taskbar can do more.** DesktopIsland puts a little island right inside it: your music,
your containers and the things that need your attention, without one more window to switch to.

Free and open source.

> **Heads up: this app is vibe-coded.** It was built largely with AI assistants. It's a hobby project
> provided as is, so expect rough edges. The code is open: have a look before you trust it, and report what breaks.

### [⬇ Download for Windows](https://github.com/DerspexGor/DesktopIsland/releases/latest)

## Why you'll like it

- **Always in sight, never in the way.** It lives in the taskbar and can hide when there's nothing to show.
- **One click for more.** Open the panel for full controls, close it and get back to work.
- **It tells you when it matters.** A new track or a crashed container pops up for a moment.
- **Yours to arrange.** Choose what you see, in which order, and what may notify you.

## 🎵 Music

See the cover and title of what's playing, pause, skip and seek without hunting for the player.
Several players at once? Flip between them with your mouse wheel.
Works with players and browsers that support Windows media controls.

## 🐳 Docker

For developers: see your containers with CPU and memory, start or stop a whole project in one click,
and find out right away when something crashes. Requires the Docker CLI.

## Install

1. Download `DesktopIsland-Setup-0.1.0.exe` from the [latest release](https://github.com/DerspexGor/DesktopIsland/releases/latest).
2. Run it. No administrator rights and no separate .NET install needed.
3. The app isn't code-signed yet, so Windows may warn you. Click **More info → Run anyway**.

To start it with Windows, turn on **Settings → General → Start with Windows** (the Settings window opens from the tray icon).

## Good to know

- Windows 10 (1809) or later, 64-bit.
- The taskbar has to be horizontal. The island appears on the primary screen.
- A very crowded taskbar can overlap it.

Found a bug or have an idea? [Open an issue](https://github.com/DerspexGor/DesktopIsland/issues).

## For developers

Built with WinUI 3 and .NET 10. You need Visual Studio 2026 with the **WinUI application development**
workload and the Windows 10 SDK 10.0.26100. Open `DesktopIsland.slnx`, select `x64` and run.

Want to add your own extension? See the [extension guide](docs/EXTENSIONS.md).

## License

[MIT](LICENSE): use it, change it, share it.
