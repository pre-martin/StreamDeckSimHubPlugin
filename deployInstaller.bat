@echo off
setlocal

rem Script to build the plugin and the installer.
rem Usage: deployInstaller.bat [debug|release] [version]
rem
rem Requires Node with StreamDeck CLI installed. See "doc/Release.adoc"

set "CONFIG=Release"
if /i "%~1" == "debug" set "CONFIG=Debug"
set "BUILD_VERSION=0.0.0-dev"
if not "%~2" == "" set "BUILD_VERSION=%~2"

echo.
echo Building for configuration: %CONFIG%
echo Building version: %BUILD_VERSION%
echo.

dotnet publish StreamDeckSimHub.Plugin\StreamDeckSimHub.Plugin.csproj -c %CONFIG% "-p:Version=%BUILD_VERSION%"
if %errorlevel% neq 0 (
    echo Failed to build/publish StreamDeckSimHub.Plugin
    exit /b %errorlevel%
)

dotnet build StreamDeckSimHub.Installer\StreamDeckSimHub.Installer.csproj -c %CONFIG% "-p:Version=%BUILD_VERSION%"
if %errorlevel% neq 0 (
    echo Failed to build StreamDeckSimHub.Installer
    exit /b %errorlevel%
)
copy "StreamDeckSimHub.Installer\bin\%CONFIG%\StreamDeckSimHub.Installer-v%BUILD_VERSION%.exe" build\


