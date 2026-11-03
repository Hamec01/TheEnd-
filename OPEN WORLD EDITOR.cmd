@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0engine\run-project-editor.ps1"
if errorlevel 1 pause
