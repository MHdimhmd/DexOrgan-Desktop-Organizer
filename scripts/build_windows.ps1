# Builds, tests and creates the two release archives.
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
& cmd /c "build.bat nopause";             if ($LASTEXITCODE) { exit 1 }
& cmd /c "tests\build_tests.bat nopause"; if ($LASTEXITCODE) { exit 1 }
$v = "1.5.5"
$stage = Join-Path $root "dist\portable"
New-Item -ItemType Directory -Force $stage | Out-Null
Copy-Item dist\DexOrgan.exe, README.md, README_EN.md, LICENSE -Destination $stage -Force
Compress-Archive -Path "$stage\*" -DestinationPath "dist\DexOrgan-$v-win64-portable.zip" -Force
Compress-Archive -Path src, tests, resources, scripts, .github, *.bat, *.ps1, *.md, LICENSE, .gitignore -DestinationPath "dist\DexOrgan-$v-source.zip" -Force
Write-Host "Archives are in dist\"
