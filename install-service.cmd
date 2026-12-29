@echo off
rem Installa Dual Desktop Mirror come SERVIZIO di Windows: parte con Windows e a ogni accesso, compare in Servizi.
setlocal
cd /d "%~dp0"
set "NAME=DualDesktopMirror"
set "DEST=%ProgramFiles%\%NAME%"
net session >nul 2>&1
if errorlevel 1 (
  echo Servono i permessi di amministratore: li richiedo...
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
if not exist "%~dp0publish-portable\%NAME%.exe" if not exist "%~dp0publish\%NAME%.exe" (
  echo Prima compila il programma: build.cmd oppure publish-portable.cmd
  pause
  exit /b 1
)
sc stop %NAME% >nul 2>&1
taskkill /im %NAME%.exe /f >nul 2>&1
timeout /t 2 /nobreak >nul
sc delete %NAME% >nul 2>&1
schtasks /Delete /TN "%NAME%" /F >nul 2>&1
mkdir "%DEST%" 2>nul
if exist "%~dp0publish-portable\%NAME%.exe" (
  copy /y "%~dp0publish-portable\%NAME%.exe" "%DEST%\" >nul
) else (
  xcopy /y /e /q "%~dp0publish\*" "%DEST%\" >nul
)
sc create %NAME% binPath= "\"%DEST%\%NAME%.exe\" --service" start= auto DisplayName= "Dual Desktop Mirror"
sc description %NAME% "Mostra sul secondo monitor una copia del desktop del monitor principale. Avvia l'agente nella sessione dell'utente."
sc failure %NAME% reset= 86400 actions= restart/5000
sc start %NAME%
echo.
echo Fatto. Ora lo trovi in Servizi come Dual Desktop Mirror e parte da solo con Windows.
echo Per toglierlo: uninstall-service.cmd
pause
