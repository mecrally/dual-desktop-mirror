# Dual Desktop Mirror

**Dual desktop for Windows 11: mirror (duplicate) your desktop icons on the second monitor.**
Windows shows desktop icons only once, so a dual-monitor setup leaves the second desktop empty.
DualDesktopMirror shows a live copy of your real desktop (wallpaper, icons, selection, size) on the second monitor,
and forwards mouse and keyboard to the real desktop. Windows stays in *Extend* mode, so each monitor keeps its own windows.

> **Status: experimental prototype (v0.5.4).** Built for Windows 11, tested only on the author's PC. Use at your own risk.

Not to be confused with screen-streaming tools also called "Desktop Mirror": this one does not stream or share your screen,
it only duplicates the desktop icons across your monitors.

## How it works
It uses the Windows DWM thumbnail API to show the desktop window (Progman) of the main monitor inside a borderless
window placed just above the wallpaper on the second monitor. No icon is redrawn, no file is copied.

## Features
- Live mirror of the main monitor's desktop on the second monitor (same icons, same positions).
- Click, Ctrl/Shift+click, **rubber-band selection**, mouse wheel (Ctrl + wheel resizes icons) and keyboard (F2, Delete, Ctrl+C...) work on the second monitor.
- **Right click on the second monitor:** the real Windows menu (Refresh, New, Undo, Terminal...) opens on the monitor you clicked and the pointer stays there.
- **Drag and drop uses Windows' own drop targets:** dropping a file on a folder, on the Recycle Bin, on a program or on the desktop does exactly what Windows does
  (move on the same drive, copy on another, Ctrl = copy, Shift = move), with the native progress windows and the "Move to..." drag hints. Dragging an icon on empty space moves it by grid steps.
  Dragging an icon uses the Windows Shell drag: semi-transparent icon (thumbnail and shortcut arrow included), the "Move to Recycle Bin" label
  next to the pointer and the highlighted target, like on the main monitor.
- **Double click opens on the monitor you clicked** (files, folders, shortcuts, Recycle Bin, This PC...): the window is moved there if the program opens it elsewhere.
- Runs silently: no tray icon, no window in the taskbar, with its own icon and file description.
- Can run as a **Windows service** (starts with Windows and at every logon) or as a logon task.
- Writes a log to `%LOCALAPPDATA%\DualDesktopMirror\log.txt`.

## Known issues
- The Start menu is not mirrored: Windows opens a single Start menu, always on the main monitor. A live copy was tried in v0.6 and removed because it did not work reliably and interfered with Alt+Tab.
- Pressing Enter on a selected icon opens it on the main monitor (double click is handled correctly).
- The pointer disappears for a moment on right click (it goes to the main monitor to open the menu, then comes back).
- The Windows menu may flash for a moment on the main monitor before it moves to the second one.
- Programs that remember their window position can show a brief flicker when moved to the right monitor.
- Icons you manually placed on the second monitor in the real desktop stay hidden under the mirror.
- The executable is not code-signed, so SmartScreen or antivirus tools may warn about it. The source is public and the release is built by GitHub Actions.
- Only one mirror (main monitor -> second monitor) is supported.

## Download
Go to **Releases** and pick what you prefer. Both use the same program:
- **Portable:** `DualDesktopMirror.exe`, a single file with nothing to install. Double-click it to start. Stop it with `Ctrl+Alt+Q` or `DualDesktopMirror.exe --quit`.
- **Service (plug and play):** `DualDesktopMirror-<version>-win-x64.zip`. Extract it anywhere and double-click `install-service.cmd` (it asks for administrator rights).
  The mirror then starts with Windows and at every logon, with no icon and no window, and appears in *Services* as "Dual Desktop Mirror". Remove it with `uninstall-service.cmd`.

The zip also has `install-startup.cmd` / `uninstall-startup.cmd` (a logon task instead of a service, no administrator rights needed in most cases),
`stop.cmd` and `mostra-log.cmd` (copies the last lines of the log to the clipboard).

Options: `--start` (ignored, kept for compatibility), `--src progman|root`, `--nowall`, `--monitor N`, `--source N`, `--quit`, `--service`.

## How the service works
A service alone cannot draw on your desktop (Windows isolates services in session 0), so it launches the same program as an agent in your session and keeps it running.
Stop the running mirror with `Ctrl+Alt+Q`, `stop.cmd` or `DualDesktopMirror.exe --quit` (the service will not restart it until the next logon).

## Build
Requires the .NET 10 SDK.
```
dotnet publish DualDesktopMirror.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
Or run `publish-portable.cmd`. Pushing a tag like `v0.5.3` builds the portable exe and the zip with the service installer on GitHub Actions and attaches both to a Release.

## In italiano
Duplica le icone del desktop di Windows 11 sul secondo monitor, restando in modalità *Estendi*. Mostra in diretta il desktop vero
sul secondo monitor e inoltra mouse e tastiera. Bug noto: con il tasto destro sul secondo monitor il puntatore salta sul principale
e il menu si apre solo lì. Trascinando un file sul monitor di destra compare solo "Copia", mai "Sposta" (corretti nella 0.4). Il menu Start non viene duplicato (Windows ne apre uno solo, sul monitor principale). Da *Releases* scarichi l'exe portable (un solo file) oppure lo zip con il servizio: estrai e fai doppio clic su `install-service.cmd` (parte con Windows, senza icona). In alternativa `install-startup.cmd`.

## License
MIT
