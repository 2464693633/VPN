param(
    [string]$Version = "0.1.0-alpha.1",
    [string]$RuntimeIdentifier = "win-x64",
    [switch]$SelfContained,
    [switch]$SkipPublish,
    [string]$InnoSetupCompiler
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $repoRoot "src/ProxyManager.App/ProxyManager.App.csproj"
$outputRoot = Join-Path $repoRoot "Output"
$installerScript = Join-Path $outputRoot "ProxyManager.iss"
$publishDir = Join-Path $outputRoot "publish"
$installerRoot = Join-Path $outputRoot "Installer"
$checksumsPath = Join-Path $installerRoot "checksums.txt"
$installerBaseName = "ProxyManager-Setup-$RuntimeIdentifier-v$Version"
$installerPath = Join-Path $installerRoot "$installerBaseName.exe"

if (-not (Test-Path $installerScript)) {
    throw "Inno Setup script is missing: $installerScript"
}

if (-not $SkipPublish) {
    if (Test-Path $publishDir) {
        Remove-Item $publishDir -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $publishDir | Out-Null

    $selfContainedValue = if ($SelfContained) { "true" } else { "false" }

    dotnet publish $appProject `
        -c Release `
        -r $RuntimeIdentifier `
        --self-contained $selfContainedValue `
        -p:Version=$Version `
        -p:InformationalVersion=$Version `
        -p:PublishSingleFile=false `
        -o $publishDir
}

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

if (-not $InnoSetupCompiler) {
    $candidatePaths = @(
        (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6/ISCC.exe"),
        (Join-Path $env:ProgramFiles "Inno Setup 6/ISCC.exe")
    )

    $InnoSetupCompiler = $candidatePaths |
        Where-Object { $_ -and (Test-Path $_) } |
        Select-Object -First 1
}

if (-not $InnoSetupCompiler -or -not (Test-Path $InnoSetupCompiler)) {
    throw "Inno Setup compiler was not found. Install Inno Setup 6 or pass -InnoSetupCompiler <path-to-ISCC.exe>."
}

New-Item -ItemType Directory -Force -Path $installerRoot | Out-Null

if (Test-Path $installerPath) {
    Remove-Item $installerPath -Force
}

& $InnoSetupCompiler `
    "/DVersion=$Version" `
    "/DRuntimeIdentifier=$RuntimeIdentifier" `
    "/O$installerRoot" `
    "/F$installerBaseName" `
    $installerScript

if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compiler failed with exit code $LASTEXITCODE."
}

if (-not (Test-Path $installerPath)) {
    throw "Expected installer was not created: $installerPath"
}

$existingChecksumLines = @()
if (Test-Path $checksumsPath) {
    $installerFileNamePattern = [regex]::Escape((Split-Path -Leaf $installerPath)) + "$"
    $existingChecksumLines = Get-Content $checksumsPath |
        Where-Object { $_ -and ($_ -notmatch $installerFileNamePattern) }
}

$hash = Get-FileHash -Algorithm SHA256 -Path $installerPath
$checksumLine = "$($hash.Hash.ToLowerInvariant())  $(Split-Path -Leaf $installerPath)"
@($existingChecksumLines + $checksumLine) | Set-Content -Encoding UTF8 $checksumsPath

Write-Host "Installer package created:"
Write-Host "  $installerPath"
Write-Host "Checksums:"
Write-Host "  $checksumsPath"
