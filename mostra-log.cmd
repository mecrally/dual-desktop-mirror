@echo off
rem Copia negli appunti le ultime righe del log: poi incollale nella chat.
set "LOG=%LOCALAPPDATA%\DualDesktopMirror\log.txt"
if not exist "%LOG%" (
  echo Non trovo il log: %LOG%
  pause
  exit /b 1
)
powershell -NoProfile -Command "Get-Content -LiteralPath '%LOG%' -Tail 150 | Set-Clipboard"
echo Ultime 150 righe del log copiate negli appunti. Incollale nella chat (Ctrl+V).
pause
