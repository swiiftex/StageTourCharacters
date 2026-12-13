# Builds the mod against your Stage Tour install and packages a release into dist\.
#
# Needs MelonLoader in the game folder, and the game started once with it so that MelonLoader\Il2CppAssemblies exists.
# Rebuild after a Stage Tour update (start the game once first so those are regenerated).
#
#   .\build.ps1
#   .\build.ps1 -Game "D:\SteamLibrary\steamapps\common\STAGE TOUR" -Install
param(
    [string]$Game = "C:\Program Files (x86)\Steam\steamapps\common\STAGE TOUR",
    [switch]$Install
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

if (-not (Test-Path (Join-Path $Game "MelonLoader\Il2CppAssemblies"))) {
    throw "No MelonLoader\Il2CppAssemblies in $Game. Install MelonLoader and start the game once first."
}

$project = Join-Path $root "src\StageTourCharacters"
dotnet build (Join-Path $project "StageTourCharacters.csproj") -c Release "-p:GameDir=$Game"
if ($LASTEXITCODE -ne 0) { throw "build failed" }

$dll = Join-Path $project "bin\Release\net6.0\StageTourCharacters.dll"
$version = [regex]::Match((Get-Content (Join-Path $project "CharacterSwap.cs") -Raw), 'MelonInfo\(.+?,\s*"[^"]+",\s*"([^"]+)"').Groups[1].Value
if (-not $version) { throw "could not read the version from CharacterSwap.cs" }

# The zip mirrors the game folder, so it can be extracted straight into it.
$dist = Join-Path $root "dist"
$stage = Join-Path $dist "StageTourCharacters"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
$mods = New-Item -ItemType Directory -Force (Join-Path $stage "Mods")
$models = New-Item -ItemType Directory -Force (Join-Path $stage "UserData\StageTourCharacters")
Copy-Item $dll $mods
Copy-Item (Join-Path $root "packaging\PUT YARGCHAR FILES HERE.txt") $models
$zip = Join-Path $dist "StageTourCharacters-v$version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip
Write-Host "Packaged $zip"

if ($Install) {
    if (Get-Process StageTour -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle }) { throw "Close Stage Tour before installing." }
    New-Item -ItemType Directory -Force (Join-Path $Game "Mods") | Out-Null
    Copy-Item $dll (Join-Path $Game "Mods") -Force
    Write-Host "Installed into $Game\Mods"
}
