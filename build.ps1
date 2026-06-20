# Build single-file self-contained MicDrop.exe -> dist\MicDrop.exe
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

# (re)generate the pixel-art logo + icon from source matrix
powershell -ExecutionPolicy Bypass -File "$PSScriptRoot\tools\generate-logo.ps1"

dotnet publish -c Release
$src = "bin\Release\net10.0-windows\win-x64\publish\MicDrop.exe"
New-Item -ItemType Directory -Force dist | Out-Null
Copy-Item $src dist\MicDrop.exe -Force
Write-Host "OK -> dist\MicDrop.exe"
