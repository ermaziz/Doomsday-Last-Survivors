<#
.SYNOPSIS
    Publishes the client, CLI and API Server for every supported platform.

.DESCRIPTION
    Every target is published self-contained, so the user installs nothing: the
    .NET runtime travels inside the binary. With PublishSingleFile the result
    is a single executable per platform.

.EXAMPLE
    ./build/publish-all.ps1
    ./build/publish-all.ps1 -Configuration Release
#>
[CmdletBinding()]
param(
    [string] $Configuration = "Release",
    [string] $OutputRoot = "artifacts",
    [switch] $SkipPackaging
)

$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "../src/FesticalDoomsday.Client/FesticalDoomsday.Client.csproj"
$cliProject = Join-Path $PSScriptRoot "../tools/FesticalDoomsday.Cli/FesticalDoomsday.Cli.csproj"
$wpfProject = Join-Path $PSScriptRoot "../src/FesticalDoomsday.Client.Wpf/FesticalDoomsday.Client.Wpf.csproj"
$serverProject = Join-Path $PSScriptRoot "../src/FesticalDoomsday.Server/FesticalDoomsday.Server.csproj"
$serverSettingTemplate = Join-Path $PSScriptRoot "../src/FesticalDoomsday.Server/setting.template.json"
$coreProject = Join-Path $PSScriptRoot "../src/FesticalDoomsday.Client.Core/FesticalDoomsday.Client.Core.csproj"
$solution = Join-Path $PSScriptRoot "../FesticalDoomsdayClient.sln"
$targets = @(
    @{ Rid = "win-x64";   Folder = "windows-x64" },
    @{ Rid = "linux-x64"; Folder = "linux-x64" },
    @{ Rid = "linux-arm64"; Folder = "linux-arm64" },
    @{ Rid = "osx-arm64"; Folder = "macos-arm64" },
    @{ Rid = "osx-x64";   Folder = "macos-x64" }
)

$root = if ([System.IO.Path]::IsPathRooted($OutputRoot)) { $OutputRoot } else { Join-Path $PSScriptRoot "../$OutputRoot" }
if (Test-Path $root) {
    Remove-Item -Path $root -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $root | Out-Null

$sevenZip = $null
if (-not $SkipPackaging) {
    $sevenZipCommand = Get-Command 7z -ErrorAction SilentlyContinue
    if ($null -eq $sevenZipCommand) {
        $sevenZipCommand = Get-Command 7zz -ErrorAction SilentlyContinue
    }
    if ($null -eq $sevenZipCommand) {
        $sevenZipCommand = Get-Command 7zr -ErrorAction SilentlyContinue
    }
    if ($null -eq $sevenZipCommand) {
        throw "7-Zip (7z/7zz/7zr) not found; install 7-Zip or run with -SkipPackaging."
    }
    $sevenZip = $sevenZipCommand.Source
}

# Il2CppDumper ships loose in an "App Data" folder next to the executable
# (single-file publish would otherwise bundle the Content files inside the
# exe where the runner cannot execute them from). Copy it into every
# publish output so the folder sits beside the app binary.
function Copy-AppData([string] $OutDir) {
    $src = Join-Path $PSScriptRoot "../src/FesticalDoomsday.Client.Core/App Data"
    if (-not (Test-Path $src)) {
        throw "App Data folder not found at $src; refusing to publish without the bundled Il2CppDumper."
    }
    $dest = Join-Path $OutDir "App Data"
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Copy-Item -Recurse -Force (Join-Path $src "*") $dest
    Write-Host "    + App Data\Il2CppDumper bundled next to the executable"
}

function Assert-PublishedBinary([string] $OutDir, [string] $BinaryName) {
    $expected = Join-Path $OutDir $BinaryName
    if (-not (Test-Path $expected)) { throw "publish produced no executable: $expected" }
    $dumper = Join-Path $OutDir "App Data/Il2CppDumper/Il2CppDumper.exe"
    if (-not (Test-Path $dumper)) { throw "publish produced no bundled Il2CppDumper: $dumper" }
}

function Assert-ServerPublished([string] $OutDir, [string] $BinaryName) {
    Assert-PublishedBinary $OutDir $BinaryName
    $setting = Join-Path $OutDir "setting.json"
    if (-not (Test-Path $setting)) {
        throw "server publish produced no default setting.json next to the executable: $setting"
    }
}

function New-7zArchive([string] $WorkingDirectory, [string] $ArchivePath, [string[]] $Items) {
    if (Test-Path $ArchivePath) { Remove-Item $ArchivePath -Force }
    Push-Location $WorkingDirectory
    try {
        & $sevenZip a $ArchivePath @Items
        if ($LASTEXITCODE -ne 0) { throw "7-Zip failed to create $ArchivePath" }
    } finally {
        Pop-Location
    }
}

Write-Host "==> Build solution" -ForegroundColor Cyan
dotnet build $solution --configuration $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "solution build failed" }

foreach ($target in $targets) {
    $out = Join-Path $root $target.Folder
    $exeSuffix = if ($target.Rid -like "win-*") { ".exe" } else { "" }
    Write-Host "==> $($target.Rid)" -ForegroundColor Cyan
    dotnet publish $project `
        --configuration $Configuration `
        --runtime $target.Rid `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:PublishTrimmed=false `
        --output $out
    if ($LASTEXITCODE -ne 0) { throw "publish failed for $($target.Rid)" }
    Copy-AppData $out
    Assert-PublishedBinary $out "FesticalDoomsdayClient$exeSuffix"

    $cliOut = Join-Path $root "$($target.Folder)-cli"
    dotnet publish $cliProject `
        --configuration $Configuration `
        --runtime $target.Rid `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:PublishTrimmed=false `
        --output $cliOut
    if ($LASTEXITCODE -ne 0) { throw "CLI publish failed for $($target.Rid)" }
    Copy-AppData $cliOut
    Assert-PublishedBinary $cliOut "FesticalDoomsdayClient.Cli$exeSuffix"

    $serverOut = Join-Path $root "$($target.Folder)-server"
    dotnet publish $serverProject `
        --configuration $Configuration `
        --runtime $target.Rid `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:PublishTrimmed=false `
        --output $serverOut
    if ($LASTEXITCODE -ne 0) { throw "Server publish failed for $($target.Rid)" }
    Copy-AppData $serverOut
    $settingPath = Join-Path $serverOut "setting.json"
    if (-not (Test-Path $settingPath)) {
        Copy-Item $serverSettingTemplate $settingPath
    }
    Assert-ServerPublished $serverOut "FesticalDoomsday.Server$exeSuffix"

    if (-not $SkipPackaging) {
        New-7zArchive $out (Join-Path $root "FesticalDoomsdayClient-$($target.Folder).7z") @("FesticalDoomsdayClient$exeSuffix", "App Data")
        New-7zArchive $cliOut (Join-Path $root "FesticalDoomsdayClient.Cli-$($target.Folder).7z") @("FesticalDoomsdayClient.Cli$exeSuffix", "App Data")
        New-7zArchive $serverOut (Join-Path $root "FesticalDoomsdayServer-$($target.Folder).7z") @("FesticalDoomsday.Server$exeSuffix", "setting.json", "App Data")
    }
}

$wpfOut = Join-Path $root "windows-x64-wpf"
Write-Host "==> Windows x64 WPF" -ForegroundColor Cyan
dotnet publish $wpfProject `
    --configuration $Configuration `
    --runtime "win-x64" `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none `
    -p:PublishTrimmed=false `
    --output $wpfOut
if ($LASTEXITCODE -ne 0) { throw "WPF publish failed" }
Copy-AppData $wpfOut
Assert-PublishedBinary $wpfOut "FesticalDoomsdayClient.Wpf.exe"
if (-not $SkipPackaging) {
    New-7zArchive $wpfOut (Join-Path $root "FesticalDoomsdayClient.Wpf-windows-x64.7z") @("FesticalDoomsdayClient.Wpf.exe", "App Data")

    Write-Host "==> Core package" -ForegroundColor Cyan
    dotnet build $coreProject --configuration $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw "Core build failed" }
    $corePackOutput = Join-Path $root "core-nupkg"
    dotnet pack $coreProject --configuration $Configuration --no-build --nologo --output $corePackOutput
    if ($LASTEXITCODE -ne 0) { throw "Core pack failed" }
    $nupkg = Get-ChildItem -Path $corePackOutput -Filter "FesticalDoomsday.Client.Core.*.nupkg" | Select-Object -First 1
    if ($null -eq $nupkg) { throw "Core pack produced no .nupkg" }
    Copy-Item $nupkg.FullName (Join-Path $root "FesticalDoomsday.Client.Core-net10.0.nupkg") -Force

    $coreZipDir = Join-Path $root "core-zip"
    if (Test-Path $coreZipDir) { Remove-Item $coreZipDir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path (Join-Path $coreZipDir "lib/net10.0"), (Join-Path $coreZipDir "example") | Out-Null
    $coreBin = Join-Path $PSScriptRoot "../src/FesticalDoomsday.Client.Core/bin/$Configuration/net10.0"
    Copy-Item (Join-Path $coreBin "FesticalDoomsday.Client.Core.dll") (Join-Path $coreZipDir "lib/net10.0") -Force
    Copy-Item (Join-Path $coreBin "FesticalDoomsday.Client.Core.xml") (Join-Path $coreZipDir "lib/net10.0") -Force
    Copy-Item (Join-Path $PSScriptRoot "../packaging/core/README.md"), (Join-Path $PSScriptRoot "../packaging/core/DEPENDENCIES.md") $coreZipDir -Force
    Copy-Item (Join-Path $PSScriptRoot "../packaging/core/example/CoreIntegrationExample.csproj"), (Join-Path $PSScriptRoot "../packaging/core/example/Program.cs") (Join-Path $coreZipDir "example") -Force
    $coreZip = Join-Path $root "FesticalDoomsday.Client.Core-net10.0.zip"
    if (Test-Path $coreZip) { Remove-Item $coreZip -Force }
    Compress-Archive -Path (Join-Path $coreZipDir "*") -DestinationPath $coreZip -Force

    $releaseAssets = @(
        "FesticalDoomsdayClient-windows-x64.7z",
        "FesticalDoomsdayClient-linux-x64.7z",
        "FesticalDoomsdayClient-linux-arm64.7z",
        "FesticalDoomsdayClient-macos-arm64.7z",
        "FesticalDoomsdayClient-macos-x64.7z",
        "FesticalDoomsdayClient.Cli-windows-x64.7z",
        "FesticalDoomsdayClient.Cli-linux-x64.7z",
        "FesticalDoomsdayClient.Cli-linux-arm64.7z",
        "FesticalDoomsdayClient.Cli-macos-arm64.7z",
        "FesticalDoomsdayClient.Cli-macos-x64.7z",
        "FesticalDoomsdayServer-windows-x64.7z",
        "FesticalDoomsdayServer-linux-x64.7z",
        "FesticalDoomsdayServer-linux-arm64.7z",
        "FesticalDoomsdayServer-macos-arm64.7z",
        "FesticalDoomsdayServer-macos-x64.7z",
        "FesticalDoomsdayClient.Wpf-windows-x64.7z",
        "FesticalDoomsday.Client.Core-net10.0.zip",
        "FesticalDoomsday.Client.Core-net10.0.nupkg"
    )
    foreach ($asset in $releaseAssets) {
        if (-not (Test-Path (Join-Path $root $asset))) { throw "Missing release asset: $asset" }
    }
}

Write-Host ""
Write-Host "Published to $root" -ForegroundColor Green
Get-ChildItem -Path $root -File |
    Where-Object { $_.Extension -in ".7z", ".zip", ".nupkg" } |
    Sort-Object Name |
    Select-Object Name, @{ Name = "MB"; Expression = { [math]::Round($_.Length / 1MB, 1) } }
