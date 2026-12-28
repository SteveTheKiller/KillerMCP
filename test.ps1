# test.ps1 - the release readiness tests, run before release.ps1.
# Works in Windows PowerShell 5.1 and PowerShell 7. Needs Node.js for the native host checks.
#
#   .\test.ps1
#
# These are the same checks the Checks workflow runs, with isolated fixtures in a temp folder,
# plus the Linux checks and the .deb, .rpm and .tar.gz packages, which need WSL and are skipped without it.
# The administrator approval tests run where %ProgramData%\killer-test-machine exists and in the Checks workflow, and are skipped elsewhere.
# The approval window render, the configurator lifetime test and the executable installer reviews
# refuse to run without that file; they stay on the disposable lab with scripts\Test-All.ps1.

Set-Location -Path $PSScriptRoot

function Fail([string]$Message) {
    Write-Host ""
    Write-Host "RED: $Message" -ForegroundColor Red
    exit 1
}

function Step([string]$Message) {
    Write-Host ""
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Check([string]$Name, [scriptblock]$Body) {
    $global:LASTEXITCODE = 0
    try { & $Body }
    catch { Fail "$Name failed - fix it before releasing: $($_.Exception.Message)" }
    if ($LASTEXITCODE -ne 0) { Fail "$Name failed with exit code $LASTEXITCODE - fix it before releasing" }
}

# These files never need the tests again. Anything a test or a package reads must stay out of this list.
$docs = '^\.wrangler/|^docs/(screenshots/|[^/]+\.(md|png)$)|^(README|CHANGELOG|CONTRIBUTING|PRIVACY|SECURITY)\.md$'
. (Join-Path $PSScriptRoot 'scripts\docs-only-tests.ps1')
$pass = Start-TestPass $PSScriptRoot $docs
if ($pass.Kept) { exit 0 }

$runtime = Join-Path $PSScriptRoot 'tests\KillerMCP.Runtime.Checks\KillerMCP.Runtime.Checks.csproj'
$work = Join-Path ([IO.Path]::GetTempPath()) ('KillerMCP-test-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($work) | Out-Null

try {
    Step "Checking version consistency"
    Check 'Version consistency' { & (Join-Path $PSScriptRoot 'scripts\Test-PluginVersion.ps1') }

    Step "Building the solution (Release)"
    dotnet build (Join-Path $PSScriptRoot 'KillerMCP.slnx') -c Release --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { Fail 'Release build failed - fix it before releasing' }

    Step "Checking the workflows"
    Check 'Workflow checks' { & (Join-Path $PSScriptRoot 'scripts\Test-Workflows.ps1') }
    Check 'Workflow gate' { & (Join-Path $PSScriptRoot 'scripts\Test-WorkflowGate.ps1') }

    Step "Running the Linux checks and building the Linux package"
    Check 'Linux checks' { & (Join-Path $PSScriptRoot 'scripts\Test-Linux.ps1') -ArtifactRoot (Join-Path $work 'linux') }

    Step "Running the client, runtime and setup checks"
    Check 'Client checks' { dotnet run --project (Join-Path $PSScriptRoot 'tests\KillerMCP.Clients.Checks\KillerMCP.Clients.Checks.csproj') -c Release --no-build }
    Check 'Runtime checks' { dotnet run --project $runtime -c Release --no-build }
    Check 'Setup checks' { dotnet run --project (Join-Path $PSScriptRoot 'tests\KillerMCP.Setup.Checks\KillerMCP.Setup.Checks.csproj') -c Release --no-build }

    Step "Running the native host and browser companion checks"
    $hostExe = Join-Path $PSScriptRoot 'bin\Release\net10.0\KillerMCP.exe'
    $fixtureExe = Join-Path $PSScriptRoot 'tests\KillerMCP.Runtime.Checks\bin\Release\net10.0\KillerMCP.Runtime.Checks.exe'
    foreach ($mode in @('protocol', 'versions', 'request-id', 'pending-catalog', 'startup')) {
        $folder = Join-Path $work "host-$mode"
        [IO.Directory]::CreateDirectory($folder) | Out-Null
        Check "Host review $mode" { node (Join-Path $PSScriptRoot 'scripts\Test-NativeHost.mjs') "--review-$mode" $hostExe $folder $fixtureExe }
    }
    Check 'Native host checks' { node (Join-Path $PSScriptRoot 'scripts\Test-NativeHost.mjs') }
    Check 'Browser companion checks' { node (Join-Path $PSScriptRoot 'tests\BrowserCompanionChecks.mjs') }

    Step "Running the review regressions"
    Check 'Adapter 0.9.5 review' { dotnet run --project $runtime -c Release --no-build -- --review-adapter-095 }
    $env:KILLERMCP_PDF_CHECK_ROOT = Join-Path $work 'pdf-review'
    $env:KILLERMCP_ADAPTER_CHECK_ROOT = Join-Path $work 'adapter-review'
    $env:KILLERMCP_BENCH_CHECK_ROOT = Join-Path $work 'bench-review'
    foreach ($review in @('--review-child-input', '--review-positional-input', '--review-download-paths', '--review-data-moves', '--review-repair-trust', '--review-uac-consent', '--review-async', '--review-adapter-safety', '--review-notes-bridge', '--review-notes-workflows', '--review-integration-pdf', '--review-network-path', '--review-release-gaps', '--review-update-flavor', '--review-agent-writes', '--review-dns-caps', '--review-sign-confirm', '--review-tool-results', '--review-pdf-options', '--review-progressive-discovery', '--bench-readonly')) {
        Check "Review $review" { dotnet run --project $runtime -c Release --no-build -- $review }
    }
    Check 'Review drivers' { node (Join-Path $PSScriptRoot 'scripts\Test-ReviewDrivers.mjs') --root (Join-Path $work 'driver-checks') }
    Check 'Store updater pin' { & (Join-Path $PSScriptRoot 'scripts\Test-StoreUpdaterPin.ps1') -ScratchRoot (Join-Path $work 'store-pin') }

    Step "Building the installer review"
    Check 'Installer review build' { & (Join-Path $PSScriptRoot 'scripts\Test-InstallerReview.ps1') -ArtifactRoot (Join-Path $work 'installer-review') -BuildOnly }
} finally {
    Remove-Item Env:\KILLERMCP_PDF_CHECK_ROOT, Env:\KILLERMCP_ADAPTER_CHECK_ROOT, Env:\KILLERMCP_BENCH_CHECK_ROOT -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}

Save-TestPass $pass
Write-Host ""
if ($env:GITHUB_ACTIONS -ne 'true' -and -not (Test-Path -LiteralPath (Join-Path $env:ProgramData 'killer-test-machine') -PathType Leaf)) {
    Write-Host "SKIPPED HERE: the administrator approval tests. A test computer and the Checks workflow run them." -ForegroundColor Yellow
}
Write-Host "GREEN: release.ps1 is clear to run." -ForegroundColor Green
exit 0
