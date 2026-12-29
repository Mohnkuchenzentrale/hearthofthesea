@echo off
setlocal
cd /d "%~dp0game"
rem Liegt Godot woanders, vorher die Umgebungsvariable HEART_GODOT auf die exe setzen
if not defined HEART_GODOT set "HEART_GODOT=D:\Coding\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
if not exist "%HEART_GODOT%" (
    echo Godot nicht gefunden: %HEART_GODOT%
    pause
    exit /b 1
)
if not exist logs mkdir logs
echo Heart of the Sea wird gebaut ...
dotnet build HeartOfTheSea.csproj -v quiet --nologo
if errorlevel 1 (
    echo.
    echo Der Bau ist fehlgeschlagen.
    pause
    exit /b 1
)
rem Mit einem Namen dahinter gibt es einen eigenen Spielstand
set "WHO="
if not "%~1"=="" set "WHO=-- --player=%~1"
start "" "%HEART_GODOT%" --path . %WHO%
