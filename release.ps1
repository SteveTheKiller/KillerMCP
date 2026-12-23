#Requires -Version 7
# release.ps1 - releases the KillerMCP version named in KillerMCP.csproj.
#
#   .\release.ps1                      # the release
#   .\release.ps1 -SkipStore           # the release without the Microsoft Store, which can follow later by hand
#   .\release.ps1 -DryRun              # a rehearsal: everything up to step 9, signed
#   .\release.ps1 -DryRun -SkipSign    # the same without signing
#
# The steps, their messages, the signing and the publishing come from build\kit\ReleaseSteps.ps1, which is the same in
# every Killer app. This file holds what only KillerMCP needs. Everything has to be committed and on origin first, and
# nothing leaves this PC before step 10. KillerMCP has no landing page, so steps 8 and 13 are left out.
#
# No tests run here. test.ps1 does that, and step 2 reads the result it saved.
#
# WinGet and Chocolatey are left out on purpose. .github/workflows/winget-release.yml and chocolatey-release.yml start
# by themselves when the release is published, so submitting here too would do it twice.

[CmdletBinding()]
param(
    [switch]$DryRun,
    # SHA1 thumbprint of the code-signing certificate (40 hex characters). Without it the certificate is found by name.
    [string]$CertThumbprint = '',
    [string]$CertName = 'Open Source Developer Stephen Riley',
    [switch]$SkipSign,
    [switch]$SkipStore,
    # Where the packages go. Empty means scratch\KillerMCP-packaging in the user's folder.
    [string]$ArtifactRoot = ''
)

$ErrorActionPreference = 'Stop'
Set-Location -Path $PSScriptRoot
. (Join-Path $PSScriptRoot 'build\kit\ReleaseSteps.ps1')

# Signs a setup, then stops unless it carries the publisher key that setup itself trusts for updates. A valid signature
# from another certificate must never ship.
function Protect-Setup([string]$Path) {
    $file = Split-Path $Path -Leaf
    if ($SkipSign) { Write-Host "    -SkipSign: $file is NOT signed. Do not release this build." -ForegroundColor Red; return }
    Invoke-CodeSign -Path $Path -Description 'KillerMCP' -Url 'https://github.com/SteveTheKiller/KillerMCP' -CertThumbprint $CertThumbprint -CertName $CertName
    try { & (Join-Path $PSScriptRoot 'scripts\Assert-ReleaseInstaller.ps1') -Path $Path }
    catch { Fail "$file is not signed by the pinned KillerMCP publisher: $($_.Exception.Message)" }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 1    # Reading the version and options
Assert-ReleaseOptions -DryRun:$DryRun -SkipSign:$SkipSign
$csproj = Get-Content -Path 'KillerMCP.csproj' -Raw
if ($csproj -notmatch '<Version>([0-9]+\.[0-9]+\.[0-9]+)</Version>') { Fail 'KillerMCP.csproj has no <Version>x.y.z</Version>.' }
$Version = $Matches[1]
$Tag = "v$Version"
if ($csproj -notmatch '<ReleaseDate>([0-9]{4}-[0-9]{2}-[0-9]{2})</ReleaseDate>') { Fail 'KillerMCP.csproj has no <ReleaseDate>yyyy-MM-dd</ReleaseDate>.' }
$projectDate = $Matches[1]
$ArtifactRoot = & (Join-Path $PSScriptRoot 'scripts\Get-ArtifactRoot.ps1') -ArtifactRoot $ArtifactRoot
$outDir = Join-Path $ArtifactRoot 'installer'
Write-Host "    KillerMCP $Tag, built in $ArtifactRoot"

# ---------------------------------------------------------------------------------------------------------------------
Step 2    # Quick checks
# The engine comes first, because a moved pin would also show up as an uncommitted file.
if (-not (Test-Path 'dependencies\KillerTools\src\KillerTools.Engine\KillerTools.Engine.csproj')) {
    Fail 'The pinned KillerTools submodule is missing. Run git submodule update --init.'
}
$submodules = @(git submodule status --recursive)
if ($LASTEXITCODE -ne 0 -or -not $submodules.Count -or @($submodules -match '^[+-]').Count) {
    Fail 'The KillerTools submodule is missing or differs from the pinned commit.'
}
$repo = Assert-ReleaseRepository -Version $Version -FactFiles @()
Assert-TestPass -Repository $PSScriptRoot -Helper (Join-Path $PSScriptRoot 'scripts\docs-only-tests.ps1') -HowToTest 'Run test.ps1 here first.'
if (-not $SkipSign) { Assert-SimplySign }

# These two publish after the release is public, so their logins and keys are checked now.
$packageRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt'
try { & (Join-Path $packageRepo 'Test-PublishReady.ps1') }
catch { Fail "packages.killertools.net could not be published: $($_.Exception.Message)" }
$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XP8M0LV7XTWKG5'; PackageUrl = "https://killertools.net/store/killermcp/$Version/KillerMCP-Store.exe" }
if (-not $SkipSign -and -not $SkipStore) {
    try { & $storeScript @storeArgs -PreflightOnly }
    catch { Fail "The Microsoft Store is not ready for a submission: $($_.Exception.Message)" }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 3    # Text and package checks
Assert-ReleaseDate -Version $Version -ReleaseDate $projectDate | Out-Null
[IO.Directory]::CreateDirectory($outDir) | Out-Null
$notesFile = Join-Path $outDir "KillerMCP-$Version-notes.md"
Save-ReleaseNotes -Version $Version -Path $notesFile
Assert-NoLongDashes

dotnet restore KillerMCP.slnx
if ($LASTEXITCODE -ne 0) { Fail 'The package restore failed.' }
# The listing exits 0 even when it finds something, so its report is read instead.
$scan = dotnet list KillerMCP.slnx package --vulnerable --include-transitive --format json | Out-String
if ($LASTEXITCODE -ne 0) { Fail 'The package vulnerability check could not run.' }
try { $audit = $scan | ConvertFrom-Json }
catch { Fail "The package vulnerability report could not be read: $($_.Exception.Message)" }
$vulnerable = @(foreach ($project in @($audit.projects)) {
    foreach ($framework in @($project.frameworks)) {
        foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
            if ($package -and @($package.vulnerabilities).Count) { "$($package.id) $($package.resolvedVersion) in $(Split-Path $project.path -Leaf)" }
        }
    }
})
if ($vulnerable.Count) { Fail "These packages have a known vulnerability:`n$($vulnerable -join "`n")" }
Write-Host '    Packages: none has a known vulnerability'

# ---------------------------------------------------------------------------------------------------------------------
Step 4    # Building the Windows app
# Setup carries KillerMCP.exe, the configurator and the notifier, which the build signs before their hashes go into the
# package manifest.
$signArgs = @()
if (-not $SkipSign) {
    $signArgs = @('-SignTool', (Get-SignTool)) + $(if ($CertThumbprint) { @('-CertThumbprint', $CertThumbprint) } else { @('-CertName', $CertName) })
}
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-WindowsInstaller.ps1 -ArtifactRoot $ArtifactRoot @signArgs
if ($LASTEXITCODE -ne 0) { Fail 'The KillerMCP installer build failed.' }
$setup = Join-Path $outDir 'KillerMCP-Setup.exe'
if (-not (Test-Path $setup)) { Fail "The build made no $setup." }

# ---------------------------------------------------------------------------------------------------------------------
Step 5    # Signing and verifying
Protect-Setup $setup

# ---------------------------------------------------------------------------------------------------------------------
Step 6    # Building the other packages
# The Store setup carries its own .NET runtime. GitHub, WinGet and Chocolatey use the regular one.
Substep 'Microsoft Store setup'
pwsh -NoProfile -ExecutionPolicy Bypass -File scripts\Build-WindowsInstaller.ps1 -ArtifactRoot $ArtifactRoot -Store @signArgs
if ($LASTEXITCODE -ne 0) { Fail 'The KillerMCP Store installer build failed.' }
$storeSetup = Join-Path $outDir 'KillerMCP-Store.exe'
if (-not (Test-Path $storeSetup)) { Fail "The build made no $storeSetup." }
Protect-Setup $storeSetup

Substep 'Linux'
try { $built = @(& (Join-Path $PSScriptRoot 'scripts\Build-LinuxPackage.ps1') -ArtifactRoot $ArtifactRoot) }
catch { Fail "The Linux packages failed: $($_.Exception.Message)" }
# Their release names carry no version, so download links never go stale.
$deb, $rpm, $tgz = foreach ($name in 'KillerMCP-linux-amd64.deb', 'KillerMCP-linux-x86_64.rpm', 'KillerMCP-linux-x86_64.tar.gz') {
    $kind = $name -replace '^.*(amd64|x86_64)', ''
    $package = @($built | Where-Object { "$_".EndsWith($kind) })
    if ($package.Count -ne 1 -or -not (Test-Path $package[0])) { Fail "The Linux $kind package was not made." }
    Copy-Item -LiteralPath $package[0] -Destination (Join-Path $outDir $name) -Force
    Join-Path $outDir $name
}

# ---------------------------------------------------------------------------------------------------------------------
Step 7    # Source zip and checksums
# The updater takes the hash in front of the exact file name. The first line names the release, so an older signed list
# can't pass for a new one.
$downloads = @($setup, $storeSetup, $deb, $rpm, $tgz)
$sumsLines = @("Version  $Version") + @(foreach ($file in $downloads) {
    '{0}  {1}' -f (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path $file -Leaf)
})
$sumsFile = Join-Path $outDir 'SHA256SUMS.txt'
Set-Content -Path $sumsFile -Encoding ascii -Value ($sumsLines -join "`r`n")
Write-Host "    $($sumsLines -join "`n    ")"
$assets = $downloads + @(Save-SumsSignature $sumsFile -SkipSign:$SkipSign)

# ---------------------------------------------------------------------------------------------------------------------
Step 9    # Last stop before publishing
Stop-Rehearsal -Name 'KillerMCP' -Version $Version -Assets $assets -DryRun:$DryRun

# ---------------------------------------------------------------------------------------------------------------------
Step 10    # Pushing the commits and the tag
Publish-Commits -Name 'KillerMCP' -Version $Version -Branch $repo.Branch -Commit $repo.Commit

# ---------------------------------------------------------------------------------------------------------------------
Step 11    # Creating the GitHub release
New-GitHubRelease -Name 'KillerMCP' -Version $Version -NotesFile $notesFile -Assets $assets

# ---------------------------------------------------------------------------------------------------------------------
Step 12    # Adding the Linux packages to packages.killertools.net
$publishPackages = Join-Path $packageRepo 'Publish-Release.ps1'
Invoke-AfterRelease -What 'packages.killertools.net' -Retry "& '$publishPackages' -Repo KillerMCP -Tag $Tag -Deb '$deb' -Rpm '$rpm'" -Action {
    & $publishPackages -Repo KillerMCP -Tag $Tag -Deb $deb -Rpm $rpm
}

# ---------------------------------------------------------------------------------------------------------------------
Step 14    # Submitting to the Microsoft Store
# The Store downloads the setup from killertools.net/store, which serves it from the GitHub release. The hash makes sure
# it is the one built here.
$storeArgs.ExpectedSha256 = (Get-FileHash $storeSetup -Algorithm SHA256).Hash
$storeCommand = "& '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl) -ExpectedSha256 $($storeArgs.ExpectedSha256)"
$byHand = @()
if ($SkipStore) {
    Write-Host '    -SkipStore: nothing was submitted'
    $byHand = @("The Microsoft Store submission:  $storeCommand")
} else {
    Invoke-AfterRelease -What 'The Microsoft Store submission' -Retry $storeCommand -Action { & $storeScript @storeArgs }
}

# ---------------------------------------------------------------------------------------------------------------------
Step 15    # What is live, and what is left
Show-ReleaseResult -Name 'KillerMCP' -Version $Version -Url "https://github.com/SteveTheKiller/KillerMCP/releases/tag/$Tag" `
    -Live 'WinGet and Chocolatey started by themselves on GitHub. A failure shows on the Actions tab.' -ByHand $byHand
