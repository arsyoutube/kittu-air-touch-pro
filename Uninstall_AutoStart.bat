@echo off
title Uninstall Kittu Air Touch Pro - Remove Auto-Start
color 0c

cd /d "%~dp0"

echo ===============================================================
echo      ⚡ KITTU AIR TOUCH PRO - UNINSTALLER                     
echo ===============================================================
echo.
echo [*] Removing Kittu Air Touch Pro from Windows Auto-Start...

reg delete "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v "KittuAirTouchPro" /f >nul 2>nul
taskkill /f /im KittuAirTouchPro.exe >nul 2>nul
taskkill /f /im cloudflared.exe >nul 2>nul

echo.
echo [✓] Auto-Start has been removed. Software is stopped.
echo.
pause
