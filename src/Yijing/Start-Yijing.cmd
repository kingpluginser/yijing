@echo off
setlocal
for /d %%D in ("%USERPROFILE%\.dotnet\shared\Microsoft.WindowsDesktop.App\10.*") do (
    if exist "%%~fD\PresentationFramework.dll" (
        set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
        set "DOTNET_ROOT_X64=%USERPROFILE%\.dotnet"
    )
)
start "" /d "%~dp0" "%~dp0Yijing.exe"
endlocal
