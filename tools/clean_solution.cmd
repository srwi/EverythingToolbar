@echo off
setlocal

set "RESTART_EXPLORER=0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$bin = '%~dp0..\EverythingToolbar.Deskband\bin'; if (Test-Path -LiteralPath $bin) { foreach ($f in Get-ChildItem -LiteralPath $bin -Filter *.dll -Recurse -File) { try { [IO.File]::Open($f.FullName, 'Open', 'Write', 'None').Dispose() } catch [IO.IOException] { exit 1 } catch {} } }"
if errorlevel 1 (
    set "RESTART_EXPLORER=1"
    taskkill /f /im explorer.exe 2>nul
    timeout /t 1 /nobreak >nul
)

for %%D in (
    "EverythingSDK\x64"
    "EverythingSDK\ARM64"
    "EverythingSDK3\x64"
    "EverythingSDK3\ARM64"
    "EverythingToolbar.Core\bin"
    "EverythingToolbar.Core\obj"
    "EverythingToolbar.App\bin"
    "EverythingToolbar.App\obj"
    "EverythingToolbar.Platform\bin"
    "EverythingToolbar.Platform\obj"
    "EverythingToolbar\bin"
    "EverythingToolbar\obj"
    "EverythingToolbar.Deskband\bin"
    "EverythingToolbar.Deskband\obj"
    "EverythingToolbar.Launcher\bin"
    "EverythingToolbar.Launcher\obj"
    "Installer\output"
) do (
    if exist "%~dp0..\%%~D" rd /s /q "%~dp0..\%%~D"
)

if "%RESTART_EXPLORER%"=="1" (
    powershell -NoProfile -Command "Start-Process '%windir%\explorer.exe'"
)

pause
