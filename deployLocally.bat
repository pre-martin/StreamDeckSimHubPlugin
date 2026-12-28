@echo off
setlocal

rem Script to build deploy locally.
rem Also allows to deploy with the same "version" in manifest.json as already installed.
rem Usage: deployLocally.bat [debug|release] [version]
rem
rem Requires Node with StreamDeck CLI installed. See "doc/Release.adoc"

set CONFIG=Release
if /i "%~1" == "debug" set "CONFIG=Debug"
set "BUILD_VERSION=0.0.0-dev"
if not "%~2" == "" set "BUILD_VERSION=%~2"

echo.
echo Building for configuration: %CONFIG%
echo Building version: %BUILD_VERSION%
echo.


dotnet build StreamDeckSimHub.Plugin\StreamDeckSimHub.Plugin.csproj -c %CONFIG% "-p:Version=%BUILD_VERSION%"
dotnet publish StreamDeckSimHub.Plugin\StreamDeckSimHub.Plugin.csproj -c %CONFIG% -v:diag "-p:Version=%BUILD_VERSION%"
if %errorlevel% neq 0 exit /b 1



echo Stopping StreamDeck...
taskkill /im StreamDeck.exe /f
timeout 1 > nul

echo Stopping StreamDock...
taskkill /im StreamDock.exe /f
timeout 1 > nul

cd build
copy /y net.planetrenner.simhub.sdPlugin\manifest-streamdeck.json net.planetrenner.simhub.sdPlugin\manifest.json
xcopy net.planetrenner.simhub.sdPlugin "%AppData%\Elgato\StreamDeck\Plugins\net.planetrenner.simhub.sdPlugin\" /e /y /q
copy /y net.planetrenner.simhub.sdPlugin\manifest-streamdock.json net.planetrenner.simhub.sdPlugin\manifest.json
xcopy net.planetrenner.simhub.sdPlugin "%AppData%\HotSpot\StreamDock\Plugins\net.planetrenner.simhub.sdPlugin\" /e /y /q
cd ..

start "" /d "%ProgramFiles%\Elgato\StreamDeck" "%ProgramFiles%\Elgato\StreamDeck\StreamDeck.exe"
start "" /d "%ProgramFiles(x86)%\StreamDock" "%ProgramFiles(x86)%\StreamDock\StreamDock.exe"
