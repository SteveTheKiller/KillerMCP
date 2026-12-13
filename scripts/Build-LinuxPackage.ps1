param([string]$ArtifactRoot = '', [switch]$SkipTest)

# Build killermcp_<version>_amd64.deb, which installs KillerMCP in /opt/KillerMCP. WSL packs it with dpkg-deb.
# The package carries the .NET runtime, because most Linux systems have no .NET 10 package to depend on.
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
$package = Join-Path $output "killermcp_${version}_amd64.deb"
& wsl.exe -e bash (Get-LinuxPath (Join-Path $PSScriptRoot 'linux\build-deb.sh')) (Get-LinuxPath (Join-Path $ArtifactRoot 'staging\linux-x64-store')) $version (Get-LinuxPath $output) | Out-Null
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $package)) { throw 'The Linux package was not built.' }
if (-not $SkipTest) {
    & wsl.exe -e bash (Get-LinuxPath (Join-Path $PSScriptRoot 'linux\test-deb.sh')) (Get-LinuxPath $package) $version | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'The Linux package failed its check.' }
}
Write-Output $package
