@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0run-editor-bridge.ps1"
if errorlevel 1 pause
