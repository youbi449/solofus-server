@echo off
setlocal ENABLEEXTENSIONS

cd /d "%~dp0"
set "ROOT=%cd%"

set "AUTH_SCRIPT=%ROOT%\Start_AUTH.bat"
set "WORLD_SCRIPT=%ROOT%\Start_WORLD.bat"

if not exist "%AUTH_SCRIPT%" (
    echo [ERREUR] Script introuvable : %AUTH_SCRIPT%
    goto :error
)

if not exist "%WORLD_SCRIPT%" (
    echo [ERREUR] Script introuvable : %WORLD_SCRIPT%
    goto :error
)

echo [INFO] Build du serveur d'authentification...
call "%AUTH_SCRIPT%" --build-only
if errorlevel 1 goto :error

echo [INFO] Build du serveur monde...
call "%WORLD_SCRIPT%" --build-only
if errorlevel 1 goto :error

echo [INFO] Lancement du serveur d'authentification...
start "Solofus - Auth" "%AUTH_SCRIPT%" --no-build

powershell -NoProfile -Command "Start-Sleep -Seconds 2" >nul

echo [INFO] Lancement du serveur monde...
start "Solofus - World" "%WORLD_SCRIPT%" --no-build

echo.
echo [OK] Les serveurs auth et world ont ete lances dans des fenetres separees.
goto :end

:error
echo.
echo Appuyez sur une touche pour fermer...
pause >nul

:end
endlocal
