param(
    [switch]$BumpPatch,
    [switch]$SkipTests,
    [ValidateSet("All", "EXE", "MSIX")]
    [string]$Target = "All"
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $Root

$Dotnet = @("dotnet", "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe", "$env:ProgramFiles\dotnet\dotnet.exe") |
    Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } |
    Select-Object -First 1
if (-not $Dotnet) { throw ".NET SDK not found." }

$Iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

$CsprojPath = Join-Path $Root "Source\InterestCalculatorNative.csproj"
$IssPath = Join-Path $Root "Source\Installer\InterestCalculator.iss"
$ManifestPath = Join-Path $Root "Source\Package.appxmanifest"

# Read & optionally bump version consistently across csproj, iss, and Package.appxmanifest
$csprojText = Get-Content $CsprojPath -Raw
if ($csprojText -notmatch '<Version>(\d+)\.(\d+)\.(\d+)</Version>') {
    throw "Could not read <Version> from $CsprojPath"
}
$major = [int]$Matches[1]; $minor = [int]$Matches[2]; $patch = [int]$Matches[3]
if ($BumpPatch) { $patch++ }
$AppVer = "$major.$minor.$patch"
$MsixVer = "$major.$minor.$patch.0"

if ($BumpPatch) {
    $csprojText = $csprojText -replace '<Version>\d+\.\d+\.\d+</Version>', "<Version>$AppVer</Version>"
    Set-Content $CsprojPath $csprojText -NoNewline
}

$issText = Get-Content $IssPath -Raw
$issUpdated = $issText -replace '#define MyAppVersion "\d+\.\d+\.\d+"', "#define MyAppVersion `"$AppVer`""
if ($issUpdated -ne $issText) { Set-Content $IssPath $issUpdated -NoNewline }

$manifestText = Get-Content $ManifestPath -Raw
$manifestUpdated = [regex]::Replace($manifestText, '(<Identity\b[^>]*?\bVersion=")\d+\.\d+\.\d+\.\d+(")', "`${1}$MsixVer`$2")
if ($manifestUpdated -ne $manifestText) { Set-Content $ManifestPath $manifestUpdated -NoNewline }

Write-Host "=== Interest Calculator Dual-Distribution Build v$AppVer ===" -ForegroundColor Cyan

if (-not $SkipTests) {
    $scratch = "C:\Users\GARVIT SEMLANI\.gemini\antigravity\brain\7a6838b6-680f-4dba-822b-ec6e3ece4861\scratch"
    foreach ($proj in @("$scratch\LedgerVerify\LedgerVerify.csproj", "$scratch\DesignerVerify\DesignerVerify.csproj")) {
        if (Test-Path $proj) {
            Write-Host "Running test suite: $proj"
            & $Dotnet run -c Release --project $proj
            if ($LASTEXITCODE -ne 0) { throw "Test suite failed: $proj" }
        }
    }
}

$ExeOutDir = Join-Path $Root "Releases\EXE"
$MsixOutDir = Join-Path $Root "Releases\MSIX"
$StoreOutDir = Join-Path $Root "Releases\MicrosoftStore"
New-Item -ItemType Directory -Force -Path $ExeOutDir, $MsixOutDir, $StoreOutDir | Out-Null

# 1. Build EXE Installer Distribution
if ($Target -eq "All" -or $Target -eq "EXE") {
    Write-Host "`n[1/2] Building Unpackaged Self-Contained EXE & Installer..." -ForegroundColor Green
    $pubStage = Join-Path $env:TEMP "ic-exe-pub-$AppVer"
    if (Test-Path $pubStage) { Remove-Item $pubStage -Recurse -Force }

    & $Dotnet publish $CsprojPath -c Release -r win-x64 --self-contained true -p:StorePackage=false -o $pubStage
    if ($LASTEXITCODE -ne 0) { throw "EXE publish failed." }

    if (-not $Iscc) { throw "Inno Setup 6 (ISCC.exe) not found." }
    & $Iscc "/DPublishDir=$pubStage" "/DMyAppVersion=$AppVer" "/DOutputDir=$ExeOutDir" $IssPath
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed." }
}

# 2. Build MSIX & Microsoft Store Upload Package
if ($Target -eq "All" -or $Target -eq "MSIX") {
    Write-Host "`n[2/2] Building MSIX & Microsoft Store Upload Package..." -ForegroundColor Green
    $msixStageRaw = Join-Path $Root "Releases\MSIX\_stage"
    if (Test-Path $msixStageRaw) { Remove-Item $msixStageRaw -Recurse -Force }
    $msixStage = $msixStageRaw.Replace('\', '/') + '/'

    & $Dotnet build $CsprojPath -c Release -p:Platform=x64 -p:StorePackage=true -p:UapAppxPackageBuildMode=SideloadOnly -p:AppxSymbolPackageEnabled=false "-p:AppxPackageDir=$msixStage" -v:minimal
    if ($LASTEXITCODE -ne 0) { throw "MSIX build failed." }

    $builtMsix = Get-ChildItem $msixStageRaw -Filter "*.msix" -Recurse | Select-Object -First 1
    if (-not $builtMsix) { throw "No .msix package produced in $msixStage" }

    $msixDest = Join-Path $MsixOutDir "InterestCalculator-v$AppVer-x64.msix"
    Copy-Item $builtMsix.FullName $msixDest -Force

    # Create .msixupload container (ZIP containing the Store-ready .msix)
    $uploadDest = Join-Path $StoreOutDir "InterestCalculator-v$AppVer-x64.msixupload"
    $uploadZip = "$uploadDest.zip"
    if (Test-Path $uploadDest) { Remove-Item $uploadDest -Force }
    if (Test-Path $uploadZip) { Remove-Item $uploadZip -Force }
    Compress-Archive -Path $msixDest -DestinationPath $uploadZip -Force
    Move-Item -Path $uploadZip -Destination $uploadDest -Force

    Remove-Item $msixStageRaw -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Host "`n=== Build Complete ===" -ForegroundColor Cyan
Get-ChildItem (Join-Path $Root "Releases") -Recurse -File | Select-Object FullName, @{N="SizeMB";E={[Math]::Round($_.Length/1MB, 2)}} | Format-Table -AutoSize
