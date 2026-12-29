@echo off
rem Toglie il servizio Dual Desktop Mirror.
setlocal
set "NAME=DualDesktopMirror"
net session >nul 2>&1
if errorlevel 1 (
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
sc stop %NAME% >nul 2>&1
taskkill /im %NAME%.exe /f >nul 2>&1
timeout /t 2 /nobreak >nul
sc delete %NAME%
rmdir /s /q "%ProgramFiles%\%NAME%" 2>nul
echo.
echo Servizio rimosso.
pause
