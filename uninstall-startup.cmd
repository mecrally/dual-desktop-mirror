@echo off
rem Toglie l'avvio automatico e ferma il programma.
setlocal
set "NAME=DualDesktopMirror"
set "DEST=%LOCALAPPDATA%\%NAME%"
if exist "%DEST%\%NAME%.exe" "%DEST%\%NAME%.exe" --quit >nul 2>nul
schtasks /Delete /TN "%NAME%" /F
echo.
echo Avvio automatico rimosso. I file restano in %DEST% e puoi cancellare quella cartella.
pause
