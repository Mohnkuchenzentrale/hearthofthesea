@echo off
setlocal
cd /d "%~dp0web"
where node >nul 2>nul
if errorlevel 1 (
    echo Node.js fehlt. Es liefert die Webseite an den Browser aus.
    pause
    exit /b 1
)
echo Heart of the Sea wird fuer den Browser gebaut ...
if exist dist rmdir /s /q dist
dotnet publish HeartOfTheSea.Web.csproj -c Release -v quiet --nologo -o dist
if errorlevel 1 (
    echo.
    echo Der Bau ist fehlgeschlagen.
    pause
    exit /b 1
)
echo.
echo Das Spiel laeuft unter http://localhost:8123
echo Dieses Fenster offen lassen. Zum Beenden schliessen.
set OPEN_BROWSER=1
node server.mjs dist/wwwroot 8123
pause
