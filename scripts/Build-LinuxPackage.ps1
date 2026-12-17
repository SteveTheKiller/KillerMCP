param([string]$ArtifactRoot = '', [switch]$SkipTest)

# Build the Linux packages, which install KillerMCP in /opt/KillerMCP or run from an unpacked folder:
#   killermcp_<version>_amd64.deb, killermcp-<version>-1.x86_64.rpm and killermcp-<version>-linux-x86_64.tar.gz
# WSL packs them with dpkg-deb, rpmbuild and tar, so it needs those, plus rpm2cpio and cpio for the check.
# The packages carry the .NET runtime, because most Linux systems have no .NET 10 package to depend on.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$ArtifactRoot = & (Join-Path $PSScriptRoot 'Get-ArtifactRoot.ps1') -ArtifactRoot $ArtifactRoot
$version = ([regex]::Match((Get-Content -LiteralPath (Join-Path $root 'KillerMCP.csproj') -Raw), '<Version>(\d+\.\d+\.\d+)</Version>')).Groups[1].Value
if (-not $version) { throw 'KillerMCP.csproj has no version.' }

& (Join-Path $PSScriptRoot 'Build-NativePackage.ps1') -RuntimeIdentifier linux-x64 -SelfContained -SkipTest -ArtifactRoot $ArtifactRoot | Out-Null

function Get-LinuxPath([string]$Path) {
    $linux = & wsl.exe -e wslpath -a ($Path.Replace('\', '/'))
    if ($LASTEXITCODE -ne 0 -or -not $linux) { throw "WSL cannot open $Path" }
    $linux
}
$output = Join-Path $ArtifactRoot 'packages\linux-x64'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$packages = @("killermcp_${version}_amd64.deb", "killermcp-$version-1.x86_64.rpm", "killermcp-$version-linux-x86_64.tar.gz") | ForEach-Object { Join-Path $output $_ }
foreach ($package in $packages) { Remove-Item -LiteralPath $package -Force -ErrorAction SilentlyContinue }
& wsl.exe -e bash (Get-LinuxPath (Join-Path $PSScriptRoot 'linux\build-packages.sh')) (Get-LinuxPath (Join-Path $ArtifactRoot 'staging\linux-x64-store')) $version (Get-LinuxPath $output) | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The Linux packages were not built.' }
foreach ($package in $packages) { if (-not (Test-Path -LiteralPath $package)) { throw "The Linux package was not built: $package" } }
if (-not $SkipTest) {
    & wsl.exe -e bash (Get-LinuxPath (Join-Path $PSScriptRoot 'linux\test-packages.sh')) (Get-LinuxPath $output) $version | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'The Linux packages failed their check.' }
}
Write-Output $packages
