@echo off
chcp 65001 >nul
setlocal

if exist "%ProgramFiles%\dotnet\host\fxr" (
    set "DOTNET_ROOT=%ProgramFiles%\dotnet"
) else if exist "%USERPROFILE%\.dotnet\host\fxr" (
    set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
)
if defined DOTNET_ROOT set "PATH=%DOTNET_ROOT%;%PATH%"

set "GODOT_EXE=%LOCALAPPDATA%\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe"
set "PROJECT_DIR=%~dp0godot"

if not exist "%GODOT_EXE%" (
    echo [ERROR] Godot 4.8 Mono not found at:
    echo   %GODOT_EXE%
    pause
    exit /b 1
)

echo Building C# assemblies...
dotnet build "%PROJECT_DIR%\WenJianLu.Godot.csproj" --no-restore --nologo -v minimal
if errorlevel 1 (
    dotnet build "%PROJECT_DIR%\WenJianLu.Godot.csproj" --nologo -v minimal
    if errorlevel 1 (
        echo [ERROR] Build failed.
        pause
        exit /b 1
    )
)

start "" "%GODOT_EXE%" --path "%PROJECT_DIR%" %*
endlocal
