@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0laser.ps1" -Hand -Bluetooth || pause
