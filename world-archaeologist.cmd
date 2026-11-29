@echo off
setlocal
if exist "%USERPROFILE%\.dotnet\dotnet.exe" (
    set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
    set "PATH=%USERPROFILE%\.dotnet;%PATH%"
)
set "CLI_EXE=%~dp0src\CLI\bin\Release\net10.0\world-archaeologist.exe"
if not exist "%CLI_EXE%" (
    dotnet build "%~dp0" -c Release -m:2 >nul
)
"%CLI_EXE%" %*
exit /b %ERRORLEVEL%
