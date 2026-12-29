@echo off
rem Ferma DualDesktopMirror (anche se parte dall'avvio automatico).
if exist "%LOCALAPPDATA%\DualDesktopMirror\DualDesktopMirror.exe" "%LOCALAPPDATA%\DualDesktopMirror\DualDesktopMirror.exe" --quit
if exist "%~dp0publish\DualDesktopMirror.exe" "%~dp0publish\DualDesktopMirror.exe" --quit
if exist "%~dp0publish-portable\DualDesktopMirror.exe" "%~dp0publish-portable\DualDesktopMirror.exe" --quit
if exist "%~dp0DualDesktopMirror.exe" "%~dp0DualDesktopMirror.exe" --quit
