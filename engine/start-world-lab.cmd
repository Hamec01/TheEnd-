@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0run-world-lab.ps1"
if errorlevel 1 pause
