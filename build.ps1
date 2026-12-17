$ErrorActionPreference = "Stop"

$projectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$gameManaged = "D:\steam\steamapps\common\Warhammer 40,000 Rogue Trader\WH40KRT_Data\Managed"
$ummDir = "$env:USERPROFILE\AppData\LocalLow\Owlcat Games\Warhammer 40000 Rogue Trader\UnityModManager"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
if (-not (Test-Path $gameManaged)) { throw "Game Managed directory not found at $gameManaged" }

$distDir = Join-Path $projectDir "dist"
if (Test-Path $distDir) { Remove-Item $distDir -Recurse -Force }
New-Item -ItemType Directory -Path "$distDir\Builds" -Force | Out-Null

$outDll = Join-Path $distDir "AutoLevelUpPro.dll"

$refs = @(
    "$gameManaged\0Harmony.dll",
    "$ummDir\UnityModManager.dll",
    "$gameManaged\Code.dll",
    "$gameManaged\RogueTrader.GameCore.dll",
    "$gameManaged\RogueTrader.SharedTypes.dll",
    "$gameManaged\LocalizationShared.dll",
    "$gameManaged\Kingmaker.Localization.Enums.dll",
    "$gameManaged\Kingmaker.Enums.dll",
    "$gameManaged\Kingmaker.Blueprints.Base.dll",
    "$gameManaged\Kingmaker.Blueprints.JsonSystem.Hepers.dll",
    "$gameManaged\Kingmaker.UI.Models.Tooltip.Base.dll",
    "$gameManaged\StateHasher.dll",
    "$gameManaged\MemoryPack.dll",
    "$gameManaged\Utility.DotNetExtensions.dll",
    "$gameManaged\Kingmaker.EntitySystem.Stats.Base.dll",
    "$gameManaged\Kingmaker.EntitySystem.Interfaces.dll",
    "$gameManaged\Kingmaker.PubSubSystem.Core.Interfaces.dll",
    "$gameManaged\Kingmaker.ElementsSystem.Interfaces.dll",
    "$gameManaged\Kingmaker.Controllers.Interfaces.dll",
    "$gameManaged\Owlcat.Runtime.Core.dll",
    "$gameManaged\Owlcat.Runtime.UI.dll",
    "$gameManaged\Newtonsoft.Json.dll",
    "$gameManaged\UnityEngine.CoreModule.dll",
    "$gameManaged\UnityEngine.IMGUIModule.dll",
    "$gameManaged\UnityEngine.TextRenderingModule.dll",
    "$gameManaged\netstandard.dll"
)

$srcFiles = Get-ChildItem (Join-Path $projectDir "src") -Filter "*.cs" | Select-Object -ExpandProperty FullName

$rspLines = @(
    '/nologo',
    '/target:library',
    '/optimize+',
    '/utf8output',
    "/out:`"$outDll`""
)
foreach ($r in $refs) {
    if (Test-Path $r) {
        $rspLines += "/reference:`"$r`""
    }
}
foreach ($s in $srcFiles) {
    $rspLines += "`"$s`""
}

$rspPath = Join-Path $projectDir "build.rsp"
[System.IO.File]::WriteAllLines($rspPath, $rspLines, [System.Text.Encoding]::UTF8)

Write-Host "Compiling AutoLevelUpPro.dll..."
& $csc "@$rspPath"
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
Remove-Item $rspPath -Force -ErrorAction SilentlyContinue

Copy-Item (Join-Path $projectDir "Info.json") (Join-Path $distDir "Info.json") -Force
Copy-Item (Join-Path $projectDir "Builds\builds.json") (Join-Path $distDir "Builds\builds.json") -Force
if (Test-Path (Join-Path $projectDir "Builds\rt_planner_map.json")) {
    Copy-Item (Join-Path $projectDir "Builds\rt_planner_map.json") (Join-Path $distDir "Builds\rt_planner_map.json") -Force
}
if (Test-Path (Join-Path $projectDir "Builds\en_feature_guids.json")) {
    Copy-Item (Join-Path $projectDir "Builds\en_feature_guids.json") (Join-Path $distDir "Builds\en_feature_guids.json") -Force
}
if (Test-Path (Join-Path $projectDir "Builds\gear_profiles.json")) {
    Copy-Item (Join-Path $projectDir "Builds\gear_profiles.json") (Join-Path $distDir "Builds\gear_profiles.json") -Force
}
if (Test-Path (Join-Path $projectDir "Builds\item_tags.json")) {
    Copy-Item (Join-Path $projectDir "Builds\item_tags.json") (Join-Path $distDir "Builds\item_tags.json") -Force
}
if (Test-Path (Join-Path $projectDir "README.md")) {
    Copy-Item (Join-Path $projectDir "README.md") (Join-Path $distDir "README.md") -Force
}

# Install into Rogue Trader UnityModManager\AutoLevelUpPro (preserving Settings.json and imported_builds.json if present)
$installDir = Join-Path $ummDir "AutoLevelUpPro"
$settingsPath = Join-Path $installDir "Settings.json"
$importedPath = Join-Path $installDir "Builds\imported_builds.json"
$savedSettings = $null
$savedImported = $null
if (Test-Path $settingsPath) {
    $savedSettings = [System.IO.File]::ReadAllBytes($settingsPath)
}
if (Test-Path $importedPath) {
    $savedImported = [System.IO.File]::ReadAllBytes($importedPath)
}
if (Test-Path $installDir) { Remove-Item $installDir -Recurse -Force }
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item "$distDir\*" $installDir -Recurse -Force
if ($null -ne $savedSettings) {
    [System.IO.File]::WriteAllBytes($settingsPath, $savedSettings)
}
if ($null -ne $savedImported) {
    [System.IO.File]::WriteAllBytes($importedPath, $savedImported)
}

# Package Nexus-ready ZIP (auto-reads Version from Info.json)
$modVersion = (Get-Content (Join-Path $projectDir "Info.json") -Raw -Encoding UTF8 | ConvertFrom-Json).Version
$archivesDir = Join-Path (Split-Path -Parent $projectDir) "archives"
if (-not (Test-Path $archivesDir)) { New-Item -ItemType Directory -Path $archivesDir -Force | Out-Null }
$zipPath = Join-Path $archivesDir "AutoLevelUpPro_$modVersion.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Push-Location $distDir
7z a -tzip $zipPath * | Out-Null
Pop-Location

Write-Host "Build and install succeeded!"
Write-Host "  Installed to: $installDir"
Write-Host "  Nexus ZIP:    $zipPath"
