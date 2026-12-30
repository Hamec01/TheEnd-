@echo off
powershell.exe -NoProfile -File "%~dp0..\engine\run-zone-editor.ps1"
if errorlevel 1 pause
