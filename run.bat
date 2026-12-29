@echo off
cd /d "%~dp0"
if not exist "dist\DexOrgan.exe" call build.bat
if exist "dist\DexOrgan.exe" start "" "dist\DexOrgan.exe"
