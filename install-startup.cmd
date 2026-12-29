@echo off
rem Avvio automatico a ogni accesso, senza icona e senza finestre (attivita' pianificata di Windows).
setlocal
cd /d "%~dp0"
set "NAME=DualDesktopMirror"
set "DEST=%LOCALAPPDATA%\%NAME%"
if not exist "%~dp0%NAME%.exe" if not exist "%~dp0publish-portable\%NAME%.exe" if not exist "%~dp0publish\%NAME%.exe" (
  echo Non trovo DualDesktopMirror.exe accanto a questo file. Estrai tutto lo zip, oppure compila con build.cmd o publish-portable.cmd.
  pause
  exit /b 1
)
if exist "%DEST%\%NAME%.exe" "%DEST%\%NAME%.exe" --quit >nul 2>nul
timeout /t 2 /nobreak >nul
mkdir "%DEST%" 2>nul
if exist "%~dp0%NAME%.exe" (
  copy /y "%~dp0%NAME%.exe" "%DEST%\" >nul
) else if exist "%~dp0publish-portable\%NAME%.exe" (
  copy /y "%~dp0publish-portable\%NAME%.exe" "%DEST%\" >nul
) else (
  xcopy /y /e /q "%~dp0publish\*" "%DEST%\" >nul
)
schtasks /Create /TN "%NAME%" /TR "\"%DEST%\%NAME%.exe\" --start" /SC ONLOGON /DELAY 0000:05 /RL LIMITED /F
if errorlevel 1 (
  echo.
  echo Non e' riuscito. Riprova: tasto destro su questo file, poi Esegui come amministratore.
  pause
  exit /b 1
)
start "" "%DEST%\%NAME%.exe" --start
echo.
echo Fatto. Parte da solo a ogni accesso, senza icona. Per fermarlo: stop.cmd
pause
