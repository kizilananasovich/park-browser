# Park Browser builder (PowerShell): Windows + Android -> release/v0.0.1-alpha/
# Usage: ./build.ps1 [-Target windows|android|all]
param([ValidateSet('windows','android','all')][string]$Target = 'all')
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$Version = '0.0.1'
$Tag = "v$Version-alpha"
$Out = "release/$Tag"
New-Item -ItemType Directory -Force -Path $Out | Out-Null

function Build-Windows {
  Write-Host "=== Windows (dotnet publish, self-contained) ==="
  taskkill /IM ParkBrowser.exe /F 2>$null | Out-Null
  if (Test-Path ParkBrowser-Windows/dist-final) { Remove-Item -Recurse -Force ParkBrowser-Windows/dist-final }
  dotnet publish ParkBrowser-Windows/src/ParkBrowserWin.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ParkBrowser-Windows/dist-final
  if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }
  Copy-Item ParkBrowser-Windows/dist-final/ParkBrowser.exe "$Out/ParkBrowser.exe" -Force
  Copy-Item ParkBrowser-Windows/src/ui.html "$Out/ui.html" -Force
  if (Test-Path ParkBrowser-Windows/src/ParkBrowser.ico) { Copy-Item ParkBrowser-Windows/src/ParkBrowser.ico "$Out/ParkBrowser.ico" -Force }
  New-Item -ItemType Directory -Force -Path ParkBrowser-Windows/release | Out-Null
  Copy-Item ParkBrowser-Windows/dist-final/ParkBrowser.exe ParkBrowser-Windows/release/ParkBrowser.exe -Force
  Copy-Item ParkBrowser-Windows/src/ui.html ParkBrowser-Windows/release/ui.html -Force
  Write-Host "Windows -> $Out/ParkBrowser.exe (+ ui.html)"
}

function Build-Android {
  Write-Host "=== Android (build-android.sh via bash) ==="
  bash ./build-android.sh
  if ($LASTEXITCODE -ne 0) { throw "build-android.sh failed: $LASTEXITCODE" }
  Copy-Item ParkBrowser-Android/ParkBrowser.apk "$Out/ParkBrowser.apk" -Force
  New-Item -ItemType Directory -Force -Path ParkBrowser-Android/release | Out-Null
  Copy-Item ParkBrowser-Android/ParkBrowser.apk ParkBrowser-Android/release/ParkBrowser.apk -Force
  Write-Host "Android -> $Out/ParkBrowser.apk"
}

switch ($Target) {
  'windows' { Build-Windows }
  'android' { Build-Android }
  default { Build-Windows; Build-Android }
}

Write-Host ""
Write-Host "=== Release $Tag ==="
Get-ChildItem $Out | Format-Table Name, Length -AutoSize
Write-Host "SHA-256:"
Get-ChildItem "$Out/ParkBrowser.exe","$Out/ParkBrowser.apk" -ErrorAction SilentlyContinue | ForEach-Object {
  $h = Get-FileHash $_.FullName -Algorithm SHA256
  Write-Host "$($h.Hash)  $($_.Name)"
}
Write-Host ""
Write-Host "Done: $Out/"
