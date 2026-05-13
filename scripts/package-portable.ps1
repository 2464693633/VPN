param(
    [string]$Version = "0.1.0-alpha.1",
    [string]$RuntimeIdentifier = "win-x64",
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $repoRoot "src/ProxyManager.App/ProxyManager.App.csproj"
$artifactsRoot = Join-Path $repoRoot "artifacts"
$publishRoot = Join-Path $artifactsRoot "publish"
$packageRoot = Join-Path $artifactsRoot "packages"
$publishDir = Join-Path $publishRoot "ProxyManager-$RuntimeIdentifier"
$packageName = "ProxyManager-Portable-$RuntimeIdentifier-v$Version"
$zipPath = Join-Path $packageRoot "$packageName.zip"
$checksumsPath = Join-Path $packageRoot "checksums.txt"

if (Test-Path $publishDir) {
    Remove-Item $publishDir -Recurse -Force
}

New-Item -ItemType Directory -Force -Path $publishRoot | Out-Null
New-Item -ItemType Directory -Force -Path $packageRoot | Out-Null

$selfContainedValue = if ($SelfContained) { "true" } else { "false" }

dotnet publish $appProject `
    -c Release `
    -r $RuntimeIdentifier `
    --self-contained $selfContainedValue `
    -p:Version=$Version `
    -p:InformationalVersion=$Version `
    -p:PublishSingleFile=false `
    -o $publishDir

$requiredFiles = @(
    "ProxyManager.App.exe",
    "tools/sing-box/sing-box.exe",
    "tools/sing-box/wintun.dll"
)

foreach ($relativePath in $requiredFiles) {
    $path = Join-Path $publishDir $relativePath
    if (-not (Test-Path $path)) {
        throw "Required publish file is missing: $relativePath"
    }
}

if (Test-Path $zipPath) {
    Remove-Item $zipPath -Force
}

Compress-Archive -Path (Join-Path $publishDir "*") -DestinationPath $zipPath -Force

$hash = Get-FileHash -Algorithm SHA256 -Path $zipPath
"$($hash.Hash.ToLowerInvariant())  $(Split-Path -Leaf $zipPath)" | Set-Content -Encoding UTF8 $checksumsPath

Write-Host "Portable package created:"
Write-Host "  $zipPath"
Write-Host "Checksums:"
Write-Host "  $checksumsPath"
