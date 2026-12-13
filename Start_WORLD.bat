@echo off
setlocal ENABLEEXTENSIONS

cd /d "%~dp0"

set "MSBUILD_EXE=%ProgramFiles(x86)%\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"

set "SKIP_BUILD=0"
set "BUILD_ONLY=0"
set /A "WORLD_MAX_RETRIES=0"
if /I "%~1"=="--retry-once" set /A "WORLD_MAX_RETRIES=1"
if /I "%~1"=="--no-build" set "SKIP_BUILD=1"
if /I "%~1"=="--build-only" set "BUILD_ONLY=1"
set /A "WORLD_RETRY_COUNT=0"

:launch
echo [INFO] Stopping previous World instances...
taskkill /F /T /IM "Stump.GUI.WorldConsole.exe" >nul 2>&1
taskkill /F /T /IM "Stump.Server.WorldServer.exe" >nul 2>&1
powershell -NoProfile -Command "Start-Sleep -Seconds 1" >nul

if "%SKIP_BUILD%"=="0" (
    echo [INFO] Building WorldConsole...
    if exist "%MSBUILD_EXE%" (
        "%MSBUILD_EXE%" gui\Stump.GUI.WorldConsole\Stump.GUI.WorldConsole.csproj /p:Configuration=Debug /p:UseSharedCompilation=false /m:1 /nr:false
    ) else (
        dotnet build gui\Stump.GUI.WorldConsole\Stump.GUI.WorldConsole.csproj -c Debug /p:UseSharedCompilation=false /m:1 /nr:false
    )
    if errorlevel 1 (
        echo [ERROR] World build failed.
        exit /b 1
    )
)

if "%BUILD_ONLY%"=="1" (
    exit /b 0
)

echo [INFO] Launching WorldConsole...
pushd "%~dp0Run\Debug\WorldServer" >nul
Stump.GUI.WorldConsole.exe
set "WORLD_EXIT=%ERRORLEVEL%"
popd >nul

if "%WORLD_EXIT%"=="0" (
    exit /b 0
)

if %WORLD_RETRY_COUNT% GEQ %WORLD_MAX_RETRIES% (
    echo [INFO] World exited with code %WORLD_EXIT%. No automatic restart configured.
    exit /b %WORLD_EXIT%
)

set /A "WORLD_RETRY_COUNT+=1"
echo [WARN] World exited with code %WORLD_EXIT%. Controlled retry %WORLD_RETRY_COUNT%/%WORLD_MAX_RETRIES%.
goto launch
