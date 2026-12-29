@echo off
title Install Creed8 Notepad
if not exist "%~dp0files\install.ps1" (
  echo Please extract the zip first: right-click it, choose Extract All,
  echo then run this installer from the extracted folder.
  echo.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0files\install.ps1"
if errorlevel 1 (
  echo.
  if not defined CI pause
  exit /b 1
)
