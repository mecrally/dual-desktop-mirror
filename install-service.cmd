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
rem Usa l'exe accanto a questo file (zip della release), oppure quello compilato per ultimo (publish\ o publish-portable\)
set "SRC="
for /f "usebackq delims=" %%F in (`powershell -NoProfile -Command "$f=@('%~dp0%NAME%.exe','%~dp0publish\%NAME%.exe','%~dp0publish-portable\%NAME%.exe'); $best=$null; foreach($x in $f){ if(Test-Path -LiteralPath $x){ if(-not $best -or (Get-Item -LiteralPath $x).LastWriteTime -gt (Get-Item -LiteralPath $best).LastWriteTime){ $best=$x } } }; $best"`) do set "SRC=%%F"
if not defined SRC (
  echo Non trovo DualDesktopMirror.exe accanto a questo file. Estrai tutto lo zip, oppure compila con build.cmd o publish-portable.cmd.
  pause
  exit /b 1
)
for %%I in ("%SRC%") do set "SRCDIR=%%~dpI"
echo Installo: %SRC%
sc stop %NAME% >nul 2>&1
taskkill /im %NAME%.exe /f >nul 2>&1
timeout /t 2 /nobreak >nul
sc delete %NAME% >nul 2>&1
schtasks /Delete /TN "%NAME%" /F >nul 2>&1
mkdir "%DEST%" 2>nul
if /i "%SRCDIR%"=="%~dp0publish\" (
  xcopy /y /e /q "%SRCDIR%*" "%DEST%\" >nul
) else (
  copy /y "%SRC%" "%DEST%\" >nul
)
if errorlevel 1 (
  echo ERRORE: non riesco a copiare i file in "%DEST%". Chiudi DualDesktopMirror e riprova.
  pause
  exit /b 1
)
sc create %NAME% binPath= "\"%DEST%\%NAME%.exe\" --service" start= auto DisplayName= "Dual Desktop Mirror"
sc description %NAME% "Mostra sul secondo monitor una copia del desktop del monitor principale. Avvia l'agente nella sessione dell'utente."
sc failure %NAME% reset= 86400 actions= restart/5000
sc start %NAME%
echo.
for /f "usebackq delims=" %%V in (`powershell -NoProfile -Command "(Get-Item -LiteralPath '%DEST%\%NAME%.exe').VersionInfo.FileVersion"`) do echo Versione installata: %%V
echo Fatto. Ora lo trovi in Servizi come Dual Desktop Mirror e parte da solo con Windows.
echo Per toglierlo: uninstall-service.cmd
pause
