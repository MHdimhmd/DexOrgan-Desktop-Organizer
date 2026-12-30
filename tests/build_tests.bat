@echo off
cd /d "%~dp0.."
set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "dist" mkdir "dist"
"%CSC%" /nologo /codepage:65001 /target:exe /platform:anycpu /out:dist\TestRunner.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll ^
  tests\TestRunner.cs src\Native.cs src\Core\*.cs src\Data\*.cs src\Catalog\*.cs src\Windows\*.cs > tests.log 2>&1
if errorlevel 1 (
  type tests.log
  echo TEST BUILD FAILED. Please send the file tests.log.
  if not "%~1"=="nopause" pause
  exit /b 1
)
dist\TestRunner.exe > tests.log 2>&1
set "RESULT=%ERRORLEVEL%"
type tests.log
if not "%~1"=="nopause" pause
exit /b %RESULT%
