@echo off
rem Compilazione veloce per provare (usa il .NET già installato). Risultato: publish\DualDesktopMirror.exe
cd /d "%~dp0"
echo Compilo DualDesktopMirror...
dotnet publish DualDesktopMirror.csproj -c Release -r win-x64 --self-contained false -o publish
echo.
if exist publish\DualDesktopMirror.exe (echo FATTO: publish\DualDesktopMirror.exe) else (echo ERRORE: copia il testo qui sopra e mandamelo)
pause
