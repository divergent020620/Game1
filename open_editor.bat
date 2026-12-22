@echo off
chcp 65001 >nul
setlocal

set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
set "PATH=%USERPROFILE%\.dotnet;%PATH%"
set "GODOT_EXE=%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"
set "PROJECT_DIR=%~dp0godot"

if not exist "%GODOT_EXE%" (
    echo [ERROR] Godot 4.8 Mono not found at:
    echo   %GODOT_EXE%
    pause
    exit /b 1
)

start "" "%GODOT_EXE%" --editor --path "%PROJECT_DIR%"
endlocal
