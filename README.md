# Dual Desktop Mirror

**Dual desktop for Windows 11: mirror (duplicate) your desktop icons on the second monitor.**
Windows shows desktop icons only once, so a dual-monitor setup leaves the second desktop empty.
DualDesktopMirror shows a live copy of your real desktop (wallpaper, icons, selection, size) on the second monitor,
and forwards mouse and keyboard to the real desktop. Windows stays in *Extend* mode, so each monitor keeps its own windows.

> **Status: experimental prototype (v0.5.2).** Built for Windows 11, tested only on the author's PC. Use at your own risk.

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
  While you drag, the icon(s) and name(s) follow the pointer as a semi-transparent image, like on the main monitor.
- **Double click opens on the monitor you clicked** (files, folders, shortcuts, Recycle Bin, This PC...): the window is moved there if the program opens it elsewhere.
- Runs silently: no tray icon, no window in the taskbar, with its own icon and file description.
- Can run as a **Windows service** (starts with Windows and at every logon) or as a logon task.
- *Experimental:* pressing the Windows key opens Start on the monitor where the mouse is (`--start`). It writes what it sees to the log.
- Writes a log to `%LOCALAPPDATA%\DualDesktopMirror\log.txt`.

## Known issues
- The Start menu feature (`--start`) does not work yet: Windows keeps opening Start on the main monitor. It is being investigated from the log.
- Pressing Enter on a selected icon opens it on the main monitor (double click is handled correctly).
- The pointer disappears for a moment on right click (it goes to the main monitor to open the menu, then comes back).
- The Windows menu may flash for a moment on the main monitor before it moves to the second one.
- Programs that remember their window position can show a brief flicker when moved to the right monitor.
- Icons you manually placed on the second monitor in the real desktop stay hidden under the mirror.
- The executable is not code-signed, so SmartScreen or antivirus tools may warn about it. The source is public and the release is built by GitHub Actions.
- Only one mirror (main monitor -> second monitor) is supported.

## Run
Download `DualDesktopMirror.exe` from **Releases** (portable, no installer) and run it.
Stop it with `Ctrl+Alt+Q` or `DualDesktopMirror.exe --quit`.

Options: `--start` (Windows key on the active monitor), `--src progman|root`, `--nowall`, `--monitor N`, `--source N`, `--quit`, `--service`.

## Start with Windows
- **As a service (recommended):** run `install-service.cmd` (it asks for administrator rights). The service appears in *Services* as
  "Dual Desktop Mirror" and starts the app inside your session at every logon. A service alone cannot draw on your desktop
  (Windows isolates services in session 0), so it launches the same program as an agent in your session and keeps it running.
  Remove it with `uninstall-service.cmd`.
- **As a logon task:** `install-startup.cmd` (no administrator rights needed in most cases), remove it with `uninstall-startup.cmd`.

Stop the running mirror with `Ctrl+Alt+Q`, `stop.cmd` or `DualDesktopMirror.exe --quit` (the service will not restart it until the next logon).

## Build
Requires the .NET 10 SDK.
```
dotnet publish DualDesktopMirror.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
Or run `publish-portable.cmd`. Pushing a tag like `v0.3.0` builds the portable exe on GitHub Actions and attaches it to a Release.

## In italiano
Duplica le icone del desktop di Windows 11 sul secondo monitor, restando in modalità *Estendi*. Mostra in diretta il desktop vero
sul secondo monitor e inoltra mouse e tastiera. Bug noto: con il tasto destro sul secondo monitor il puntatore salta sul principale
e il menu si apre solo lì. Trascinando un file sul monitor di destra compare solo "Copia", mai "Sposta" (corretti nella 0.4). Avvio automatico senza icona: `install-startup.cmd`.

## License
MIT
