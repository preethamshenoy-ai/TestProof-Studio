param(
    [string]$FeedDir = "$PSScriptRoot\..\..\.nuget-feed"
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
New-Item -ItemType Directory -Force -Path $FeedDir | Out-Null

$globalCache = Join-Path $env:USERPROFILE ".nuget\packages"
$visited = @{}

function Download-Pkg([string]$id, [string]$version) {
    $idLower = $id.ToLowerInvariant()
    $verLower = $version.Trim('[', ']', '(', ')').Split(',')[0].Trim().ToLowerInvariant()
    $key = "$idLower@$verLower"
    if ($visited.ContainsKey($key)) { return }
    $visited[$key] = $true

    if ($idLower.StartsWith("system.") -and (Test-Path (Join-Path $globalCache "$idLower\$verLower"))) { return }
    if (Test-Path (Join-Path $globalCache "$idLower\$verLower")) {
        $nupkgInCache = Get-ChildItem (Join-Path $globalCache "$idLower\$verLower") -Filter "*.nupkg" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($nupkgInCache) {
            Copy-Item $nupkgInCache.FullName -Destination (Join-Path $FeedDir "$idLower.$verLower.nupkg") -Force
        }
    }

    $targetFile = Join-Path $FeedDir "$idLower.$verLower.nupkg"
    if (-not (Test-Path $targetFile)) {
        $url = "https://api.nuget.org/v3-flatcontainer/$idLower/$verLower/$idLower.$verLower.nupkg"
        Write-Host "Fetching $idLower $verLower..."
        Invoke-WebRequest -Uri $url -OutFile $targetFile -UseBasicParsing
    }

    $nuspecUrl = "https://api.nuget.org/v3-flatcontainer/$idLower/$verLower/$idLower.nuspec"
    [xml]$nuspec = Invoke-RestMethod -Uri $nuspecUrl
    $groups = $nuspec.package.metadata.dependencies.group
    if ($groups) {
        $preferred = $groups | Where-Object {
            $_.targetFramework -in @('net9.0', 'net8.0', '.NETStandard2.1', '.NETStandard2.0', 'net10.0')
        }
        foreach ($g in $preferred) {
            foreach ($dep in $g.dependency) {
                if ($dep.id -and $dep.version) {
                    Download-Pkg $dep.id $dep.version
                }
            }
        }
    }
    elseif ($nuspec.package.metadata.dependencies.dependency) {
        foreach ($dep in $nuspec.package.metadata.dependencies.dependency) {
            if ($dep.id -and $dep.version) {
                Download-Pkg $dep.id $dep.version
            }
        }
    }
}

Download-Pkg "ClosedXML" "0.104.2"
Download-Pkg "DocumentFormat.OpenXml" "3.1.1"
Download-Pkg "System.Drawing.Common" "9.0.0"
Download-Pkg "Microsoft.Win32.SystemEvents" "9.0.0"
Write-Host "Done fetching packages to $FeedDir"
