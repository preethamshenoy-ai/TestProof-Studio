[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [ValidateSet("win-x64")]
    [string]$Runtime = "win-x64",
    [string]$DotNetPath = "dotnet.exe",
    [string]$PackageVersion = "1.0.0.0",
    [string]$PackageName,
    [string]$Publisher,
    [string]$PublisherDisplayName
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot\..").Path
$appProj = Join-Path $root "src\TestProofStudio.App\TestProofStudio.App.csproj"
$architecture = 'x64'

if ($PackageVersion -cnotmatch '^[1-9][0-9]{0,4}\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.0\z') {
    throw 'PackageVersion must have four numeric parts, a positive major version and a zero revision, for example 1.0.0.0.'
}
$version = [version]$PackageVersion
if ($version.Major -gt 65535 -or $version.Minor -gt 65535 -or $version.Build -gt 65535) {
    throw 'Each part of PackageVersion must be at most 65535.'
}

$identityParameters = 'PackageName', 'Publisher', 'PublisherDisplayName'
$storePackage = ($identityParameters | Where-Object { $PSBoundParameters.ContainsKey($_) }).Count -gt 0
$unsignedMarker = 'OID.2.25.311729368913984317654407730594956997722=1'
if ($storePackage) {
    if ($PackageName -cnotmatch '^[A-Za-z0-9.-]{3,50}\z' -or
        [string]::IsNullOrWhiteSpace($Publisher) -or [string]::IsNullOrWhiteSpace($PublisherDisplayName)) {
        throw 'Supply PackageName, Publisher and PublisherDisplayName exactly as shown on the Partner Center Product identity page.'
    }
    if ($Publisher.Contains($unsignedMarker)) {
        throw 'A Partner Center publisher must omit the local unsigned-package marker.'
    }
}

$dotnet = Get-Command $DotNetPath -CommandType Application -ErrorAction SilentlyContinue |
    Select-Object -First 1 -ExpandProperty Source
if (-not $dotnet) { throw "Could not find $DotNetPath. Install the .NET 10 SDK or specify its executable with -DotNetPath." }

$makeAppx = Get-Command makeappx.exe -CommandType Application -ErrorAction SilentlyContinue |
    Select-Object -First 1 -ExpandProperty Source
if (-not $makeAppx) {
    $windowsKits = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10'
    $nugetCache = $env:NUGET_PACKAGES
    if (-not $nugetCache) { $nugetCache = Join-Path $env:USERPROFILE '.nuget\packages' }
    $toolPaths = @(
        (Join-Path $windowsKits 'bin\*\x64\makeappx.exe')
        (Join-Path $windowsKits 'App Certification Kit\makeappx.exe')
        (Join-Path $nugetCache 'microsoft.windows.sdk.buildtools\*\bin\*\x64\makeappx.exe')
    )
    $makeAppx = Get-ChildItem -Path $toolPaths -File -ErrorAction SilentlyContinue |
        Sort-Object { $_.VersionInfo.FileVersionRaw } -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}
if (-not $makeAppx) { throw 'MakeAppx.exe was not found. Install the Windows SDK or add MakeAppx.exe to PATH.' }

[xml]$manifest = Get-Content -LiteralPath (Join-Path $root 'packaging\Package.appxmanifest') -Raw
$manifest.Package.Identity.Version = $PackageVersion
$manifest.Package.Identity.ProcessorArchitecture = $architecture
if ($storePackage) {
    $manifest.Package.Identity.Name = $PackageName
    $manifest.Package.Identity.Publisher = $Publisher
    $manifest.Package.Properties.PublisherDisplayName = $PublisherDisplayName
    $fileName = "${PackageName}_${PackageVersion}_${architecture}.msix"
} else {
    $manifest.Package.Identity.Publisher += ", $unsignedMarker"
    $fileName = "TestProofStudio_${PackageVersion}_${architecture}_local.msix"
}

# Generate clean PNG MSIX visual assets using System.Drawing
Add-Type -AssemblyName System.Drawing
function New-TileAsset([string]$path, [int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::FromArgb(11, 17, 32))

    $accent = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(2, 132, 199))
    $boxSize = [Math]::Min($w, $h) * 0.62
    $bx = ($w - $boxSize) / 2
    $by = ($h - $boxSize) / 2
    $g.FillRectangle($accent, [float]$bx, [float]$by, [float]$boxSize, [float]$boxSize)

    $fontSize = [float]([Math]::Max(10, $boxSize * 0.42))
    $font = New-Object System.Drawing.Font("Segoe UI", $fontSize, [System.Drawing.FontStyle]::Bold)
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::White)
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $g.DrawString("TP", $font, $white, (New-Object System.Drawing.RectangleF(0, 0, $w, $h)), $sf)

    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $font.Dispose(); $white.Dispose(); $accent.Dispose(); $g.Dispose(); $bmp.Dispose()
}

$packagesDir = Join-Path $root 'AppPackages'
$outMsix = Join-Path $packagesDir $fileName
if (Test-Path -LiteralPath $outMsix) { throw "Package already exists at $outMsix. Choose a new version or move the existing file." }

$workDir = Join-Path $packagesDir ([guid]::NewGuid().ToString('N'))
$stageDir = Join-Path $workDir 'payload'
$assetsDir = Join-Path $stageDir 'Assets'
$candidate = Join-Path $workDir $fileName
try {
    New-Item -ItemType Directory -Path $assetsDir -Force | Out-Null

    Write-Host "Publishing TestProof Studio ($Configuration, $Runtime) with the .NET Desktop Runtime..."
    & $dotnet publish $appProj -c $Configuration -r $Runtime --self-contained true -o $stageDir `
        -p:NuGetAudit=true -p:NuGetAuditMode=all -p:RestoreForceEvaluate=true
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

    $manifest.Save((Join-Path $stageDir 'AppxManifest.xml'))
    New-TileAsset (Join-Path $assetsDir 'StoreLogo.png') 50 50
    New-TileAsset (Join-Path $assetsDir 'Square44x44Logo.png') 44 44
    New-TileAsset (Join-Path $assetsDir 'Square150x150Logo.png') 150 150
    New-TileAsset (Join-Path $assetsDir 'Wide310x150Logo.png') 310 150

    Write-Host "Packaging MSIX via $makeAppx..."
    $packOutput = & $makeAppx pack /d $stageDir /p $candidate /h SHA256 /no
    if ($LASTEXITCODE -ne 0) {
        $packOutput | Write-Host
        throw "makeappx failed with exit code $LASTEXITCODE"
    }
    Write-Verbose ($packOutput -join [Environment]::NewLine)

    [System.IO.File]::Move($candidate, $outMsix)
    Write-Host "MSIX created: $outMsix"
} finally {
    if (Test-Path -LiteralPath $workDir) {
        $resolvedWorkDir = (Resolve-Path -LiteralPath $workDir).Path
        if ((Split-Path -Parent $resolvedWorkDir) -eq $packagesDir) {
            Remove-Item -LiteralPath $resolvedWorkDir -Recurse -Force
        }
    }
}
