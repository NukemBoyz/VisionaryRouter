<#
.SYNOPSIS
  Builds the Microsoft Store package: artifacts\msix\VisionaryRouter_<version>_x64.msix

.DESCRIPTION
  Publishes the desktop app and its routing engine, adds the logo images and the manifest,
  indexes the images with MakePri and packs everything with MakeAppx. The package is
  unsigned: the Store signs it after certification. To install it on a PC yourself, sign it
  with a certificate whose subject matches -Publisher.

  Copy -IdentityName, -Publisher and -PublisherDisplayName from Partner Center (your app >
  Product management > Product identity). The defaults are placeholders the Store rejects.

.EXAMPLE
  ./scripts/package-msix.ps1 -IdentityName 12345Contoso.VisionaryRouter -Publisher 'CN=ABCD1234-...' -PublisherDisplayName 'Contoso'
#>
param(
    [string]$IdentityName = 'Placeholder.VisionaryRouter',
    [string]$Publisher = 'CN=Placeholder',
    [string]$PublisherDisplayName = 'Placeholder publisher',
    # The name on the Store page. It must be one of the names reserved in Partner Center, and so must TileName.
    [string]$DisplayName = 'AV over IP RouteDeck',
    # The name in the Start menu, where space is tight.
    [string]$TileName = 'RouteDeck',
    # Four numbers ending in .0. Leave empty to derive it from Directory.Build.props (see below).
    [string]$Version = '',
    [string]$Output = "$PSScriptRoot\..\artifacts\msix"
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot

# The Store needs a four-part number ending in .0, and each upload must be higher than the
# last. 1.2.0-beta.3 becomes 1.2.3.0 (patch x 100 + beta number), and the final 1.2.0
# becomes 1.2.99.0, so betas sort before their release.
if (-not $Version) {
    $product = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version
    if ($product -notmatch '^(\d+)\.(\d+)\.(\d+)(?:-beta\.(\d+))?$') { throw "Cannot turn version '$product' into a package version; pass -Version." }
    $build = [int]$Matches[3] * 100 + $(if ($Matches[4]) { [int]$Matches[4] } else { 99 })
    $Version = "$($Matches[1]).$($Matches[2]).$build.0"
}
if ($Version -notmatch '^\d+\.\d+\.\d+\.0$') { throw "Package version '$Version' must be four numbers ending in .0." }

# MakeAppx and MakePri: from an installed Windows SDK, or from the Microsoft.Windows.SDK.BuildTools NuGet package.
function Find-Tool($name) {
    $places = @("${env:ProgramFiles(x86)}\Windows Kits\10\bin", "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools")
    $found = $places | Where-Object { Test-Path $_ } | ForEach-Object { Get-ChildItem $_ -Recurse -Filter $name -ErrorAction SilentlyContinue } |
        Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object { [version]($_.FullName -replace '.*\\(\d+\.\d+\.\d+\.\d+)\\.*', '$1') } -Descending | Select-Object -First 1
    if (-not $found) { throw "$name not found. Install the Windows SDK, or run: dotnet add package Microsoft.Windows.SDK.BuildTools (once, in any project) to fetch it." }
    $found.FullName
}
$makeAppx = Find-Tool 'makeappx.exe'
$makePri = Find-Tool 'makepri.exe'

$work = Join-Path $Output 'work'
$layout = Join-Path $work 'layout'
$pri = Join-Path $work 'pri'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force $layout, $pri | Out-Null

Write-Host "Publishing the app and engine..."
& "$PSScriptRoot\publish-desktop.ps1" -Output $layout | Out-Null

Write-Host "Drawing the logo images..."
& dotnet run --project "$root\tests\VisionaryRouter.DesktopPreview" -c Release -- --msix-assets "$pri\Assets" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Drawing the logo images failed' }
Move-Item "$pri\store-icon-300.png" $Output -Force

$manifest = Get-Content "$root\packaging\msix\AppxManifest.xml" -Raw -Encoding UTF8
$values = [ordered]@{ IdentityName = $IdentityName; Publisher = $Publisher; PublisherDisplayName = $PublisherDisplayName; DisplayName = $DisplayName; TileName = $TileName; Version = $Version }
foreach ($key in $values.Keys) { $manifest = $manifest.Replace("{{$key}}", [Security.SecurityElement]::Escape($values[$key])) }
if ($manifest -match "\{\{") { throw "The manifest still has an unfilled {{value}}." }
Set-Content "$pri\AppxManifest.xml" $manifest -Encoding utf8

# Index only the logo images, so resources.pri does not list every file of the app.
Write-Host "Indexing the logo images..."
Push-Location $pri
try {
    & $makePri createconfig /cf ..\priconfig.xml /dq en-US /pv 10.0.0 /o | Out-Null
    & $makePri new /pr . /cf ..\priconfig.xml /mn AppxManifest.xml /of resources.pri /o | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'MakePri failed' }
}
finally { Pop-Location }
Copy-Item "$pri\Assets" $layout -Recurse
Copy-Item "$pri\resources.pri", "$pri\AppxManifest.xml" $layout

$package = Join-Path $Output "VisionaryRouter_${Version}_x64.msix"
Write-Host "Packing $package ..."
& $makeAppx pack /d $layout /p $package /o | Select-Object -Last 2
if ($LASTEXITCODE -ne 0) { throw 'MakeAppx failed' }
Remove-Item $work -Recurse -Force
Write-Host ("Done: {0} ({1:N0} MB), version {2}" -f $package, ((Get-Item $package).Length / 1MB), $Version)
