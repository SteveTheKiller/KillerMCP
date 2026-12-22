param([string]$ArtifactRoot = '', [switch]$SkipPackage)

# Run the Linux checks and build and test the .deb package in this PC's WSL.
# Without WSL, or without the .NET 10 runtime in it, the part that needs it is skipped and says so.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

# WSL without a Linux installed answers with help text and an error, which is the same as no WSL here.
$machine = ''
if (Get-Command wsl.exe -ErrorAction SilentlyContinue) {
    $ErrorActionPreference = 'Continue'
    $machine = "$(& wsl.exe -e uname -m 2>$null)".Trim()
    $ErrorActionPreference = 'Stop'
}
if ($machine -ne 'x86_64') {
    Write-Host 'SKIP: the Linux checks need WSL with a 64-bit Linux on this PC.' -ForegroundColor Yellow
    $global:LASTEXITCODE = 0
    return
}

Push-Location -LiteralPath $root
try { $dotnet = & wsl.exe -e bash scripts/linux/find-dotnet.sh }
finally { Pop-Location }
if ($dotnet) {
    foreach ($checks in 'KillerMCP.Runtime.Checks', 'KillerMCP.Clients.Checks') {
        $folder = Join-Path $root "tests\$checks\bin\Release\net10.0"
        if (-not (Test-Path -LiteralPath (Join-Path $folder "$checks.dll"))) { throw "Build $checks in Release before the Linux checks." }
        Push-Location -LiteralPath $folder
        try { & wsl.exe -e $dotnet "$checks.dll" --review-linux }
        finally { Pop-Location }
        if ($LASTEXITCODE -ne 0) { throw "The Linux checks failed: $checks" }
    }
    Push-Location -LiteralPath $root
    try { & wsl.exe -u root -e bash scripts/linux/test-root-configure.sh $dotnet 'tests/KillerMCP.Clients.Checks/bin/Release/net10.0/KillerMCP.Configure.dll' }
    finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw 'The Linux checks failed: running the configurator as root' }
} else {
    Write-Host 'SKIP: the Linux path and client checks need the .NET 10 runtime in WSL.' -ForegroundColor Yellow
}

if (-not $SkipPackage) { & (Join-Path $PSScriptRoot 'Build-LinuxPackage.ps1') -ArtifactRoot $ArtifactRoot }
$global:LASTEXITCODE = 0
