@echo off
setlocal
cd /d "%~dp0"

set "CSC64=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "CSC32=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"

if exist "%CSC64%" (
    set "CSC=%CSC64%"
) else if exist "%CSC32%" (
    set "CSC=%CSC32%"
) else (
    echo.
    echo The .NET Framework C# compiler could not be found.
    echo Install or enable .NET Framework 4.x, then run this file again.
    echo.
    pause
    exit /b 1
)

echo Building ArchiveSnap.exe...
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /out:"ArchiveSnap.exe" /win32manifest:"app.manifest" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "ScreenCaptureApp.cs"

if errorlevel 1 (
    echo.
    echo Build failed. Review the compiler message above.
    echo.
    pause
    exit /b 1
)

echo.
echo Build complete:
echo %CD%\ArchiveSnap.exe
echo.
pause
