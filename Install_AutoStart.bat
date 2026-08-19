@echo off
title Install Kittu Air Touch Pro - Auto-Start Setup
color 0a

cd /d "%~dp0"

echo ===============================================================
echo      ⚡ KITTU AIR TOUCH PRO - AUTO-START INSTALLER            
echo ===============================================================
echo.
echo [*] Installing Kittu Air Touch Pro to Auto-Start on Windows Boot...
echo.

set "TARGET_DIR=%LOCALAPPDATA%\KittuAirTouchPro"

if not exist "%TARGET_DIR%" (
    mkdir "%TARGET_DIR%"
)

echo [*] Copying core files to %TARGET_DIR% ...
copy /y "KittuAirTouchPro.exe" "%TARGET_DIR%\" >nul
copy /y "cloudflared.exe" "%TARGET_DIR%\" >nul
if exist "config.json" copy /y "config.json" "%TARGET_DIR%\" >nul

echo [*] Registering with Windows Startup (Auto-Start on Boot)...
reg add "HKCU\Software\Microsoft\Windows\CurrentVersion\Run" /v "KittuAirTouchPro" /t REG_SZ /d "\"%TARGET_DIR%\KittuAirTouchPro.exe\" --silent" /f >nul

if %errorlevel% equ 0 (
    echo.
    echo ===============================================================
    echo   [✓] SUCCESS: KITTU AIR TOUCH PRO INSTALLED PERMANENTLY!
    echo ===============================================================
    echo.
    echo  - Ab laptop jab bhi On hoga, yeh software apne aap piche (background) me chal jayega.
    echo  - Aapko baar-baar koi file open karne ki zaroorat nahi hai.
    echo  - Permanent PIN: 1234 (Aap config.json me change kar sakte hain)
    echo  - Desktop par 'Kittu-Mobile-Remote-Link.html' ban gaya hai.
    echo.
    echo [*] Launching software now in background...
    start "" "%TARGET_DIR%\KittuAirTouchPro.exe"
    echo.
) else (
    echo [ERROR] Failed to register auto-start.
)

pause
