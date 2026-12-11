@echo off
rem One-click build of the UMS desktop app on this PC.
rem Gets the latest code from GitHub and builds it into the UMS-desktop-preview folder (no backup copies).
rem Needs (once): .NET 10 SDK and "dotnet workload install maui-windows".
setlocal
cd /d "%~dp0"

tasklist /FI "IMAGENAME eq Ums.App.exe" 2>nul | find /I "Ums.App.exe" >nul
if not errorlevel 1 (
  echo The UMS app is open. Please close it, then run build.bat again.
  pause
  exit /b 1
)

echo Getting the latest code from GitHub...
git checkout main || goto :failed
git pull --ff-only || goto :failed

echo Building the app. This can take a few minutes...
dotnet publish src\Ums.App\Ums.App.csproj -c Release -f net10.0-windows10.0.19041.0 -r win-x64 --self-contained true -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true -o "%~dp0UMS-desktop-preview" || goto :failed

echo.
echo Done. Open UMS-desktop-preview\Ums.App.exe
pause
exit /b 0

:failed
echo.
echo The build did not finish. Please send the messages above to Claude.
pause
exit /b 1
