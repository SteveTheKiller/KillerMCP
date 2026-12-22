# KillerMCP native release workflow.
# Builds, signs with Certum SimplySign, verifies, and publishes to GitHub and Microsoft Store.
# Run scripts/Test-All.ps1 separately for the full regression and installer suites.
# Use -DryRun to stop before tagging and publishing, or -SkipSign for an unsigned local test build.
# Use -SkipStore to publish without contacting Microsoft Store; submit its package separately later.

[CmdletBinding()]
param(
    [switch]$DryRun,
    [string]$CertThumbprint = '',
    [string]$CertName = 'Open Source Developer Stephen Riley',
    [switch]$SkipSign,
    [switch]$SkipStore,
    [string]$ArtifactRoot = ''
)

$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot

function Fail([string]$Message) {
    Write-Host "ERROR: $Message" -ForegroundColor Red
    exit 1
}

function Step([string]$Message) {
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Invoke-Checked {
    param(
        [Parameter(Mandatory)][scriptblock]$Command,
        [Parameter(Mandatory)][string]$Failure
    )
    & $Command
    if ($LASTEXITCODE -ne 0) { Fail $Failure }
}

if ($SkipSign) {
    $DryRun = $true
}

[xml]$project = Get-Content -LiteralPath 'KillerMCP.csproj' -Raw
$Version = [string]$project.Project.PropertyGroup.Version
if ($Version -notmatch '^\d+\.\d+\.\d+$') { Fail 'KillerMCP.csproj does not contain an x.y.z version.' }
# Build-NativePackage.ps1 checks all component and plugin versions once.

$Tag = "v$Version"
$ArtifactRoot = & (Join-Path $PSScriptRoot 'scripts\Get-ArtifactRoot.ps1') -ArtifactRoot $ArtifactRoot
$installer = Join-Path $ArtifactRoot 'installer\KillerMCP-Setup.exe'
# The Microsoft Store setup carries its own .NET runtime; GitHub, WinGet and Chocolatey use the regular one.
$storeInstaller = Join-Path $ArtifactRoot 'installer\KillerMCP-Store.exe'
$setups = @($installer, $storeInstaller)
$sumsFile = Join-Path $ArtifactRoot 'installer\SHA256SUMS.txt'
$changelogFile = Join-Path $PSScriptRoot 'CHANGELOG.md'
$engineProject = Join-Path $PSScriptRoot 'dependencies\KillerTools\src\KillerTools.Engine\KillerTools.Engine.csproj'

Step "Checking KillerMCP $Version release inputs"
if ((git branch --show-current).Trim() -ne 'main') { Fail 'KillerMCP releases must run from main.' }
git fetch origin main --quiet
if ($LASTEXITCODE -ne 0) { Fail 'Could not fetch origin/main.' }
if ((git rev-parse HEAD).Trim() -ne (git rev-parse origin/main).Trim()) {
    Fail 'Local main and origin/main differ. Push the reviewed source first, then rerun the release or dry run.'
}
if (-not (Test-Path -LiteralPath $engineProject -PathType Leaf)) {
    Fail 'The pinned KillerTools submodule is missing. Run git submodule update --init.'
}
$storeScript = Join-Path $PSScriptRoot 'store\Submit-StoreRelease.ps1'
$storeArgs = @{ ProductId = 'XP8M0LV7XTWKG5'; PackageUrl = "https://killertools.net/store/killermcp/$Version/KillerMCP-Store.exe" }
$submoduleState = @(git submodule status --recursive)
if ($LASTEXITCODE -ne 0 -or $submoduleState.Count -eq 0 -or @($submoduleState | Where-Object { $_ -match '^[+-]' }).Count) {
    Fail 'The KillerTools submodule is missing or differs from the pinned commit.'
}
# git grep exits 0 with matches and 1 without. Anything else means the check did not run, which
# must not pass as a clean result.
$dashMatches = @(& { $ErrorActionPreference = 'Continue'; git grep -n -I -P '[\x{2013}\x{2014}]' -- . 2>&1 })
$dashExit = $LASTEXITCODE
if ($dashExit -gt 1) { Fail "The dash check could not run (git grep exit $dashExit): $($dashMatches -join ' ')" }
if ($dashExit -eq 0) {
    Write-Host ($dashMatches -join "`n")
    Fail 'Prohibited Unicode dash characters were found.'
}

$changelog = Get-Content -LiteralPath $changelogFile -Raw
if ($changelog -match "(?m)^## \[$([regex]::Escape($Version))\] - Unreleased\r?$") {
    Fail "CHANGELOG.md section [$Version] is still marked Unreleased."
}
if ($changelog -notmatch "(?m)^## \[$([regex]::Escape($Version))\] - (\d{4}-\d{2}-\d{2})\r?$") {
    Fail "CHANGELOG.md has no dated [$Version] section."
}
$changelogDate = $Matches[1]
if ([string]$project.Project.PropertyGroup.ReleaseDate -cne $changelogDate) {
    Fail "ReleaseDate must match the changelog date $changelogDate."
}
if (-not $DryRun) {
    $dirty = @(git status --porcelain)
    if ($dirty.Count) { Fail "The working tree is not clean:`n$($dirty -join "`n")" }
    if (git tag --list $Tag) { Fail "Tag $Tag already exists locally." }
    if (git ls-remote --tags origin $Tag) { Fail "Tag $Tag already exists on origin." }
}

if (-not $SkipSign -and -not $SkipStore) {
    Step 'Checking Microsoft Store submission access'
    try { & $storeScript @storeArgs -PreflightOnly }
    catch { Fail "Microsoft Store preflight failed: $($_.Exception.Message)" }
}

# The package repository is published after the release is public, so its login and signing key are
# checked here, where -DryRun sees them, instead of failing after the tag.
Step 'Checking the package repository'
try { & (Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Test-PublishReady.ps1') }
catch { Fail "packages.killertools.net could not be published: $($_.Exception.Message)" }

Step 'Checking dependencies'
Invoke-Checked { dotnet restore KillerMCP.slnx } 'KillerMCP dependency restore failed.'
# The vulnerability listing exits 0 even when it finds something, so its report is read instead.
$vulnerabilityReport = @(dotnet list KillerMCP.slnx package --vulnerable --include-transitive --format json)
if ($LASTEXITCODE -ne 0) { Fail 'The dependency vulnerability check could not run.' }
try { $vulnerabilityData = ($vulnerabilityReport -join "`n") | ConvertFrom-Json }
catch { Fail "The dependency vulnerability report could not be read: $($_.Exception.Message)" }
$vulnerablePackages = @(foreach ($reportProject in @($vulnerabilityData.projects)) {
    foreach ($framework in @($reportProject.frameworks)) {
        foreach ($package in @($framework.topLevelPackages) + @($framework.transitivePackages)) {
            if ($package -and @($package.vulnerabilities).Count) { "$($package.id) $($package.resolvedVersion) in $(Split-Path -Leaf $reportProject.path)" }
        }
    }
})
if ($vulnerablePackages.Count) { Fail "Vulnerable dependencies were found:`n$($vulnerablePackages -join "`n")" }

$signArgs = @()
if (-not $SkipSign) {
    Step 'Finding the signing tools'
    if (-not (Get-Process -Name 'SimplySignDesktop' -ErrorAction SilentlyContinue)) {
        Fail 'SimplySign Desktop is not running. Start it, sign in, and run the release again.'
    }
    $signtool = (Get-Command signtool -ErrorAction SilentlyContinue).Source
    if (-not $signtool) {
        $kitBase = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
        if (Test-Path -LiteralPath $kitBase) {
            $signtool = Get-ChildItem -LiteralPath $kitBase -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
                Where-Object { $_.FullName -match '\\x64\\signtool\.exe$' } |
                Sort-Object FullName -Descending |
                Select-Object -First 1 -ExpandProperty FullName
        }
    }
    if (-not $signtool) { Fail 'signtool.exe was not found. Install the Windows SDK.' }
    $certArgs = if ($CertThumbprint) { @('/sha1', $CertThumbprint) } else { @('/n', $CertName) }
    # The installers' payloads carry KillerMCP.exe, the configurator and the notifier, which are signed
    # inside the build before their hashes go into the package manifest.
    $signArgs = @('-SignTool', $signtool) + $(if ($CertThumbprint) { @('-CertThumbprint', $CertThumbprint) } else { @('-CertName', $CertName) })
}

Step 'Building KillerMCP Setup'
Invoke-Checked { powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Build-WindowsInstaller.ps1 -ArtifactRoot $ArtifactRoot @signArgs } 'KillerMCP installer build failed.'
Invoke-Checked { powershell -NoProfile -ExecutionPolicy Bypass -File scripts\Build-WindowsInstaller.ps1 -ArtifactRoot $ArtifactRoot -Store @signArgs } 'KillerMCP Store installer build failed.'
foreach ($setup in $setups) { if (-not (Test-Path -LiteralPath $setup -PathType Leaf)) { Fail "Installer was not produced: $setup" } }

if ($SkipSign) {
    Write-Host 'WARNING: The installer is unsigned and cannot be published.' -ForegroundColor Red
} else {
    Step 'Signing KillerMCP Setup'
    foreach ($setup in $setups) {
        $signed = $false
        foreach ($timestampServer in @('http://timestamp.digicert.com', 'http://timestamp.sectigo.com', 'http://ts.ssl.com')) {
            & $signtool sign /fd sha256 /tr $timestampServer /td sha256 @certArgs /d 'KillerMCP' /du 'https://github.com/SteveTheKiller/KillerMCP' /v $setup
            if ($LASTEXITCODE -eq 0) { $signed = $true; break }
            Start-Sleep -Seconds 3
        }
        if (-not $signed) { Fail "Signing $(Split-Path -Leaf $setup) failed with every timestamp server." }
        & $signtool verify /pa /v $setup
        if ($LASTEXITCODE -ne 0) { Fail "The signed $(Split-Path -Leaf $setup) failed Authenticode verification." }
        $signature = Get-AuthenticodeSignature -LiteralPath $setup
        if ($signature.Status -ne 'Valid' -or -not $signature.TimeStamperCertificate) {
            Fail "$(Split-Path -Leaf $setup) does not have a valid timestamped signature."
        }
        # A valid signature from the wrong certificate must never ship, so both setups have to carry the
        # pinned KillerMCP publisher key that setup itself trusts for updates.
        try { & (Join-Path $PSScriptRoot 'scripts\Assert-ReleaseInstaller.ps1') -Path $setup }
        catch { Fail "$(Split-Path -Leaf $setup) is not signed by the pinned KillerMCP publisher: $($_.Exception.Message)" }
    }
}

Step 'Building the Linux packages'
# Build-LinuxPackage.ps1 builds the .deb, .rpm and .tar.gz in WSL and checks them. They are copied
# beside the installers under names without a version, so download links never go stale.
try { $linuxBuilt = @(& (Join-Path $PSScriptRoot 'scripts\Build-LinuxPackage.ps1') -ArtifactRoot $ArtifactRoot) }
catch { Fail "The Linux packages failed: $($_.Exception.Message)" }
$linuxNames = [ordered]@{ '.deb' = 'KillerMCP-linux-amd64.deb'; '.rpm' = 'KillerMCP-linux-x86_64.rpm'; '.tar.gz' = 'KillerMCP-linux-x86_64.tar.gz' }
$linuxAssets = foreach ($kind in $linuxNames.Keys) {
    $built = @($linuxBuilt | Where-Object { "$_".EndsWith($kind) })
    if ($built.Count -ne 1 -or -not (Test-Path -LiteralPath $built[0] -PathType Leaf)) { Fail "The Linux $kind package was not produced." }
    $target = Join-Path $ArtifactRoot "installer\$($linuxNames[$kind])"
    Copy-Item -LiteralPath $built[0] -Destination $target -Force
    $target
}
$deb, $rpm, $tgz = $linuxAssets

Step 'Writing release artifacts'
# A Linux AppImage update takes only a signed list that names the release it is offered, so an older signed list can't
# take an app back a version (KillerUI Linux/Kit/LinuxUpdateRules.cs SignedReleaseIsNewer).
$checksumLines = @("Version  $Version") + @(foreach ($setup in @($setups) + @($linuxAssets)) { "$((Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant())  $(Split-Path -Leaf $setup)" })
[IO.File]::WriteAllLines($sumsFile, @($checksumLines), [Text.Encoding]::ASCII)

# Sign SHA256SUMS.txt with the package key, the one that signs packages.killertools.net. A Linux AppImage update takes
# only a binary detached signature with SHA-512 (KillerUI Linux/Kit/ReleaseSignature.cs), so there is no --armor and the
# digest is named. The passphrase is the generic Credential Manager entry KillerTools.PackageSigningPassphrase and reaches
# WSL's gpg on stdin, never on a command line or in the environment. The helpers are copied from KillerPDF's release.ps1.
$packageKey = '4E56189FB92F45E209477D2434EB09426BAF83A0'
function ConvertTo-WslPath([string]$Path) {
    $full = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)
    '/mnt/' + $full.Substring(0, 1).ToLowerInvariant() + $full.Substring(2).Replace('\', '/')
}
# A good signature from any key in WSL's keyring is not enough: gpg's VALIDSIG line ends with the signing key's primary
# fingerprint, and that has to be the package key's.
function Assert-PackageSignature([string]$Signature, [string]$Data, [string]$Key, [string]$Failure) {
    $ErrorActionPreference = 'Continue'    # Windows PowerShell 5.1 would stop on gpg's normal stderr text
    $status = & wsl.exe --exec gpg --batch --status-fd 1 --verify (ConvertTo-WslPath $Signature) (ConvertTo-WslPath $Data) 2> $null
    $verified = $LASTEXITCODE -eq 0
    $signer = @($status | Where-Object { $_ -match '^\[GNUPG:\] VALIDSIG ' } | ForEach-Object { ($_ -split ' ')[-1] })
    if (-not $verified -or $signer.Count -ne 1 -or $signer[0] -ne $Key) { throw $Failure }
}
if (-not ('KillerTools.PackageSecret' -as [type])) {
    Add-Type -Namespace KillerTools -Name PackageSecret -MemberDefinition @'
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
private struct CREDENTIAL
{
    public int Flags; public int Type; public System.IntPtr TargetName; public System.IntPtr Comment;
    public long LastWritten; public int CredentialBlobSize; public System.IntPtr CredentialBlob;
    public int Persist; public int AttributeCount; public System.IntPtr Attributes;
    public System.IntPtr TargetAlias; public System.IntPtr UserName;
}
[System.Runtime.InteropServices.DllImport("advapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
private static extern bool CredReadW(string target, int type, int flags, out System.IntPtr credential);
[System.Runtime.InteropServices.DllImport("advapi32.dll")]
private static extern void CredFree(System.IntPtr credential);
public static string Read(string target)
{
    System.IntPtr handle;
    if (!CredReadW(target, 1, 0, out handle)) return null;
    try
    {
        var credential = (CREDENTIAL)System.Runtime.InteropServices.Marshal.PtrToStructure(handle, typeof(CREDENTIAL));
        var bytes = new byte[credential.CredentialBlobSize];
        System.Runtime.InteropServices.Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
        return System.Text.Encoding.Unicode.GetString(bytes);
    }
    finally { CredFree(handle); }
}
'@
}
$sigFile = "$sumsFile.sig"
if ($SkipSign) {
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    Write-Host "-SkipSign: SHA256SUMS.txt is not signed with the package key." -ForegroundColor Yellow
} else {
    $passphrase = [KillerTools.PackageSecret]::Read('KillerTools.PackageSigningPassphrase')
    if (-not $passphrase) { throw 'The package key''s passphrase is not in Credential Manager as KillerTools.PackageSigningPassphrase.' }
    Remove-Item -LiteralPath $sigFile -ErrorAction SilentlyContinue
    try {
        $passphrase | & wsl.exe --exec gpg --batch --yes --pinentry-mode loopback --passphrase-fd 0 --digest-algo SHA512 `
            --local-user $packageKey --detach-sign --output (ConvertTo-WslPath $sigFile) (ConvertTo-WslPath $sumsFile)
    } finally { $passphrase = $null }
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $sigFile)) { throw 'Signing SHA256SUMS.txt with the package key failed.' }
    Assert-PackageSignature $sigFile $sumsFile $packageKey 'The new SHA256SUMS.txt.sig is not the package key''s signature.'
    Write-Host "SHA256SUMS.txt signed with the package key: $sigFile" -ForegroundColor Green
}

$changelogLines = Get-Content -LiteralPath $changelogFile
$notes = New-Object System.Collections.Generic.List[string]
$inSection = $false
foreach ($line in $changelogLines) {
    if ($line -match "^## \[$([regex]::Escape($Version))\]") { $inSection = $true; continue }
    if ($inSection -and $line -match '^## \[') { break }
    if ($inSection) { $notes.Add($line) }
}
if ($notes.Count -eq 0) { Fail "Could not extract [$Version] notes from CHANGELOG.md." }
$notesFile = Join-Path $ArtifactRoot "installer\KillerMCP-$Version-notes.md"
[IO.File]::WriteAllText($notesFile, ($notes -join "`r`n"), [Text.UTF8Encoding]::new($false))

if (-not $DryRun) {
    Step "Publishing KillerMCP $Tag"
    try { & (Join-Path $PSScriptRoot 'scripts\Publish-Release.ps1') -Repository $PSScriptRoot -Tag $Tag -Assets @($installer, $storeInstaller, $deb, $rpm, $tgz, $sumsFile, $sigFile) -NotesFile $notesFile }
    catch { Fail $_.Exception.Message }
    gh release view $Tag --json url --jq '.url'
    Step 'Publishing the Linux packages to packages.killertools.net'
    # The shared Killer Tools package repository. The release is already public, so a failure here
    # is reported with the retry command instead of failing the release.
    $packageRepo = Join-Path (Split-Path $PSScriptRoot -Parent) 'killertools-apt\Publish-Release.ps1'
    try { & $packageRepo -Repo KillerMCP -Tag $Tag -Deb $deb -Rpm $rpm }
    catch {
        Write-Host "WARNING: packages.killertools.net was not updated: $($_.Exception.Message)" -ForegroundColor Yellow
        Write-Host "Retry only this step with: & '$packageRepo' -Repo KillerMCP -Tag $Tag -Deb '$deb' -Rpm '$rpm'" -ForegroundColor Yellow
    }
    if ($SkipStore) {
        Write-Host 'Microsoft Store submission skipped. Add the published installer package manually when ready.' -ForegroundColor Yellow
    } else {
        Step 'Submitting to Microsoft Store'
        $storeHash = (Get-FileHash -LiteralPath $storeInstaller -Algorithm SHA256).Hash
        try { & $storeScript @storeArgs -ExpectedSha256 $storeHash }
        catch { Fail "GitHub release is published, but Microsoft Store submission failed: $($_.Exception.Message). Retry with: & '$storeScript' -ProductId $($storeArgs.ProductId) -PackageUrl $($storeArgs.PackageUrl) -ExpectedSha256 $storeHash" }
    }
} else {
    Write-Host ''
    if (-not $SkipSign) { Write-Host 'SHA256SUMS.txt.sig would be published with the other files.' }
    Write-Host 'DryRun: release artifacts are verified. Nothing was published.' -ForegroundColor Green
}
