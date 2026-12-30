@echo off
if not exist "%~dp0app\TheEnd.WorldLab.exe" (
  echo Editor build is missing.
  pause
  exit /b 1
)
start "" /d "%~dp0app" "%~dp0app\TheEnd.WorldLab.exe"
