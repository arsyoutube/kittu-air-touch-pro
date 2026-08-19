@echo off
title Kittu Air Touch Pro - Live Remote Desktop
color 0b

:: Change to script directory
cd /d "%~dp0"

echo ===============================================================
echo        ⚡ KITTU AIR TOUCH PRO: LIVE REMOTE DESKTOP            
echo ===============================================================
echo.

:: Check Node.js
set "NODE_CMD=node"
where node >nul 2>nul
if %errorlevel% equ 0 goto CHECK_ENGINE

if exist "C:\Program Files\nodejs\node.exe" (
    set "NODE_CMD=C:\Program Files\nodejs\node.exe"
    set "PATH=%PATH%;C:\Program Files\nodejs"
    goto CHECK_ENGINE
)

echo [ERROR] Node.js is not installed.
echo Please install Node.js from https://nodejs.org/
pause
exit /b 1

:CHECK_ENGINE
if exist "RemoteEngine.exe" goto CHECK_MODULES

echo [*] Compiling Native Windows Screen & Input Engine...
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"

"%CSC%" /target:exe /out:"RemoteEngine.exe" /optimize+ "RemoteEngine.cs"
if %errorlevel% neq 0 (
    echo [ERROR] Failed to compile RemoteEngine.cs.
    pause
    exit /b 1
)
echo [OK] Native Remote Engine compiled.

:CHECK_MODULES
if exist "node_modules" goto START_SERVER

echo [*] Installing required packages...
if exist "C:\Program Files\nodejs\npm.cmd" (
    call "C:\Program Files\nodejs\npm.cmd" install
) else (
    call npm.cmd install
)

:START_SERVER
echo.
echo [*] Starting AirTouch Pro Server & Global Cloudflare Tunnel...
echo.
"%NODE_CMD%" server.js

if %errorlevel% neq 0 (
    echo.
    echo [ERROR] Server exited.
)

pause
