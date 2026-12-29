@echo off
rem Crea l'exe portable: un solo file, non serve installare nulla. Risultato: publish-portable\DualDesktopMirror.exe
cd /d "%~dp0"
echo Compilo l'exe portable...
dotnet publish DualDesktopMirror.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish-portable
echo.
if exist publish-portable\DualDesktopMirror.exe (echo FATTO: publish-portable\DualDesktopMirror.exe) else (echo ERRORE: copia il testo qui sopra e mandamelo)
pause
