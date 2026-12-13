@echo off
setlocal ENABLEEXTENSIONS

cd /d "%~dp0"

set "MSBUILD_EXE=%ProgramFiles(x86)%\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe"

set "SKIP_BUILD=0"
set "BUILD_ONLY=0"
set /A "AUTH_MAX_RETRIES=0"
if /I "%~1"=="--retry-once" set /A "AUTH_MAX_RETRIES=1"
if /I "%~1"=="--no-build" set "SKIP_BUILD=1"
if /I "%~1"=="--build-only" set "BUILD_ONLY=1"
set /A "AUTH_RETRY_COUNT=0"

:launch
echo [INFO] Stopping previous Auth instances...
taskkill /F /T /IM "Stump.GUI.AuthConsole.exe" >nul 2>&1
taskkill /F /T /IM "Stump.Server.AuthServer.exe" >nul 2>&1
powershell -NoProfile -Command "Start-Sleep -Seconds 1" >nul

if "%SKIP_BUILD%"=="0" (
	echo [INFO] Building AuthConsole...
	if exist "%MSBUILD_EXE%" (
		"%MSBUILD_EXE%" gui\Stump.GUI.AuthConsole\Stump.GUI.AuthConsole.csproj /p:Configuration=Debug /p:UseSharedCompilation=false /m:1 /nr:false
	) else (
		dotnet build gui\Stump.GUI.AuthConsole\Stump.GUI.AuthConsole.csproj -c Debug /p:UseSharedCompilation=false /m:1 /nr:false
	)
	if errorlevel 1 (
		echo [ERROR] Auth build failed.
		exit /b 1
	)
)

if "%BUILD_ONLY%"=="1" (
	exit /b 0
)

echo [INFO] Launching AuthConsole...
pushd "%~dp0Run\Debug\AuthServer" >nul
Stump.GUI.AuthConsole.exe
set "AUTH_EXIT=%ERRORLEVEL%"
popd >nul

if "%AUTH_EXIT%"=="0" (
	exit /b 0
)

if %AUTH_RETRY_COUNT% GEQ %AUTH_MAX_RETRIES% (
	echo [INFO] Auth exited with code %AUTH_EXIT%. No automatic restart configured.
	exit /b %AUTH_EXIT%
)

set /A "AUTH_RETRY_COUNT+=1"
echo [WARN] Auth exited with code %AUTH_EXIT%. Controlled retry %AUTH_RETRY_COUNT%/%AUTH_MAX_RETRIES%.
goto launch
