@echo off
rem Runs DexOrgan on a sample folder. Your real Desktop is not touched.
cd /d "%~dp0"
if not exist "dist\DexOrgan.exe" call build.bat
if not exist "dist\DexOrgan.exe" exit /b 1
set "DEXORGAN_DESKTOP=%~dp0demo\Desktop"
set "DEXORGAN_DATA=%~dp0demo\data"
if not exist "%DEXORGAN_DESKTOP%" mkdir "%DEXORGAN_DESKTOP%"
for %%f in (photo.jpg song.mp3 report.pdf "lecture notes.docx" archive.zip setup.exe unknown.zzz) do if not exist "%DEXORGAN_DESKTOP%\%%~f" echo test> "%DEXORGAN_DESKTOP%\%%~f"
set "DESK=%DEXORGAN_DESKTOP%"
if not exist "%DESK%\Counter-Strike 2.url" (
  echo [InternetShortcut]
  echo URL=steam://rungameid/730
) > "%DESK%\Counter-Strike 2.url"
if not exist "%DESK%\Notepad++.lnk" powershell -NoProfile -Command "$s=(New-Object -ComObject WScript.Shell).CreateShortcut($env:DESK+'\Notepad++.lnk');$s.TargetPath=$env:WINDIR+'\notepad.exe';$s.Save()"
if not exist "%DESK%\mytool.exe" copy "%WINDIR%\System32\where.exe" "%DESK%\mytool.exe" >nul
start "" explorer "%DEXORGAN_DESKTOP%"
start "" "dist\DexOrgan.exe"
