param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot\.."
$appProj = Join-Path $root "src\TestProofStudio.App\TestProofStudio.App.csproj"
$stageDir = Join-Path $root "AppPackages\stage"
$assetsDir = Join-Path $stageDir "Assets"
$outMsix = Join-Path $root "AppPackages\TestProofStudio_1.0.0.0_x64.msix"

if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null

Write-Host "Publishing TestProofStudio ($Configuration, $Runtime)..."
dotnet publish $appProj -c $Configuration -r $Runtime --self-contained false --no-restore -o $stageDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

Copy-Item (Join-Path $root "packaging\Package.appxmanifest") (Join-Path $stageDir "AppxManifest.xml") -Force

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

New-TileAsset (Join-Path $assetsDir "StoreLogo.png") 50 50
New-TileAsset (Join-Path $assetsDir "Square44x44Logo.png") 44 44
New-TileAsset (Join-Path $assetsDir "Square150x150Logo.png") 150 150
New-TileAsset (Join-Path $assetsDir "Wide310x150Logo.png") 310 150

$makeAppx = @(
    Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Filter "makeappx.exe" -Recurse -ErrorAction SilentlyContinue
    Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools*" -Filter "makeappx.exe" -Recurse -ErrorAction SilentlyContinue
) | Where-Object { $_.FullName -like "*\x64\makeappx.exe" } |
    Sort-Object FullName -Descending |
    Select-Object -First 1

if ($makeAppx) {
    Write-Host "Packaging MSIX via $($makeAppx.FullName)..."
    & $makeAppx.FullName pack /d $stageDir /p $outMsix /o
    if ($LASTEXITCODE -ne 0) { throw "makeappx failed with exit code $LASTEXITCODE" }
    Write-Host "MSIX created: $outMsix"
} else {
    Write-Warning "makeappx.exe not found; staged build is ready at $stageDir"
}
