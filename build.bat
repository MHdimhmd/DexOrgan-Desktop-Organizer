@echo off
rem DexOrgan build: uses only the C# compiler that is part of Windows. Nothing to install.
rem Everything needed to find a problem is saved to build.log.
cd /d "%~dp0"
set "LOG=%~dp0build.log"
> "%LOG%" echo DexOrgan build
>> "%LOG%" ver
>> "%LOG%" echo Folder: "%CD%"

if not exist "src\Program.cs" goto nosource
if not exist "resources\logo.png" goto nosource
set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" goto nocsc
>> "%LOG%" echo Compiler: "%CSC%"
if not exist "dist" mkdir "dist"

call :compile /win32icon:resources\eye.ico
if not errorlevel 1 goto ok
>> "%LOG%" echo Retrying without the application icon...
call :compile
if not errorlevel 1 goto ok
goto failed

:ok
type "%LOG%"
echo.
echo Build succeeded: dist\DexOrgan.exe
if not "%~1"=="nopause" pause
exit /b 0

:nosource
>> "%LOG%" echo ERROR: The source files are not next to build.bat.
>> "%LOG%" echo Extract the whole ZIP first (right click, Extract All), then run build.bat from the extracted folder.
goto failed

:nocsc
>> "%LOG%" echo ERROR: csc.exe was not found. .NET Framework 4.x is required.
goto failed

:failed
type "%LOG%"
echo.
echo BUILD FAILED. Please send the file build.log.
if "%~1"=="nopause" exit /b 1
start "" notepad "%LOG%"
pause
exit /b 1

:compile
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu %1 ^
  /resource:resources\logo.png,logo.png ^
  /out:dist\DexOrgan.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll ^
  src\*.cs src\Rendering\*.cs src\Core\*.cs src\Data\*.cs src\Catalog\*.cs src\Windows\*.cs >> "%LOG%" 2>&1
exit /b %ERRORLEVEL%
