@echo off
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo No se encontro el compilador de C# de .NET Framework 4.x.
    exit /b 1
)

if not exist "app.ico" (
    powershell -NoProfile -ExecutionPolicy Bypass -File "tools\make-icon.ps1"
)

"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /platform:anycpu ^
    /out:ControlVentanas.exe ^
    /win32manifest:src\app.manifest ^
    /win32icon:app.ico ^
    /reference:System.dll ^
    /reference:System.Core.dll ^
    /reference:System.Drawing.dll ^
    /reference:System.Windows.Forms.dll ^
    src\*.cs

if errorlevel 1 (
    echo.
    echo Error de compilacion.
    exit /b 1
)
echo.
echo Compilado correctamente: ControlVentanas.exe
endlocal
