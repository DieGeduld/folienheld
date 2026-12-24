@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0fernzugriff.ps1" -Entfernen || pause
