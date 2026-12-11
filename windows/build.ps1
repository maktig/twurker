# Builds Twurker for Windows: one self-contained Twurker.exe per architecture, zipped into dist\.
#   ./build.ps1                 x64 and ARM64
#   ./build.ps1 -Runtime win-x64
#   ./build.ps1 -Run            build x64 and launch it
param(
    [string[]]$Runtime = @("win-x64", "win-arm64"),
    [switch]$Run
)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

[xml]$props = Get-Content Directory.Build.props
$version = $props.Project.PropertyGroup.Version
New-Item -ItemType Directory -Force dist | Out-Null

foreach ($rid in $Runtime) {
    $out = "build\$rid"
    if (Test-Path $out) { Remove-Item -Recurse -Force $out }
    dotnet publish src\Twurker\Twurker.csproj -c Release -r $rid -o $out
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }
    $arch = $rid.Replace("win-", "")
    $zip = "dist\Twurker-$version-windows-$arch.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path "$out\Twurker.exe" -DestinationPath $zip
    Write-Host "Built $zip"
}

Get-ChildItem dist\*.zip | ForEach-Object {
    "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash.ToLower(), $_.Name
} | Set-Content dist\SHA256SUMS.txt

if ($Run) { Start-Process "build\$($Runtime[0])\Twurker.exe" }
