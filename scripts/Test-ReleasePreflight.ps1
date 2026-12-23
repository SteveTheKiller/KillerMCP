param([string]$ScratchRoot = '')

# Runs release.ps1 in a made-up repository with stand-in tools, and checks what stops it before anything is built.
# The steps every Killer app shares have their own test in KillerUI, tests/Test-ReleaseSteps.ps1.
$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$ScratchRoot = & (Join-Path $PSScriptRoot 'Get-ArtifactRoot.ps1') -ArtifactRoot $ScratchRoot
$scratch = Join-Path $ScratchRoot ('killermcp-release-preflight-' + [guid]::NewGuid().ToString('N'))
$seed = Join-Path $scratch 'seed'
$engine = Join-Path $scratch 'engine'
$remote = Join-Path $scratch 'remote.git'
$checkout = Join-Path $scratch 'checkout'
$authorName = (& git.exe -C $repository config user.name).Trim()
$authorEmail = (& git.exe -C $repository config user.email).Trim()
if (-not $authorName -or -not $authorEmail) { throw 'The repository Git identity must be configured.' }

function Git([string]$Directory, [string[]]$Arguments) {
    # git warns on stderr, which Windows PowerShell would turn into a stop; its exit code decides.
    $ErrorActionPreference = 'Continue'
    & git.exe -C $Directory @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Fixture git command failed: $($Arguments -join ' ')" }
}

function FixtureFile([string]$Path, [string]$Content) {
    [IO.Directory]::CreateDirectory((Split-Path -Parent $Path)) | Out-Null
    [IO.File]::WriteAllText($Path, $Content)
}

[IO.Directory]::CreateDirectory($engine) | Out-Null
Git $engine @('init', '--initial-branch=main', '--quiet')
Git $engine @('config', 'user.name', $authorName)
Git $engine @('config', 'user.email', $authorEmail)
FixtureFile (Join-Path $engine 'src\KillerTools.Engine\KillerTools.Engine.csproj') '<Project />'
Git $engine @('add', '.')
Git $engine @('commit', '--quiet', '-m', 'Fixture engine')

[IO.Directory]::CreateDirectory($seed) | Out-Null
Git $seed @('init', '--initial-branch=main', '--quiet')
Git $seed @('config', 'user.name', $authorName)
Git $seed @('config', 'user.email', $authorEmail)
foreach ($file in 'release.ps1', 'build\kit\ReleaseSteps.ps1', 'scripts\Get-ArtifactRoot.ps1', 'scripts\docs-only-tests.ps1') {
    [IO.Directory]::CreateDirectory((Split-Path -Parent (Join-Path $seed $file))) | Out-Null
    Copy-Item -LiteralPath (Join-Path $repository $file) -Destination (Join-Path $seed $file)
}
FixtureFile (Join-Path $seed 'test.ps1') "`$docs = '^README\.md`$'"
FixtureFile (Join-Path $seed 'KillerMCP.csproj') '<Project><PropertyGroup><Version>0.6.0</Version><ReleaseDate>2026-10-20</ReleaseDate></PropertyGroup></Project>'
FixtureFile (Join-Path $seed 'CHANGELOG.md') "## [0.6.0] - 2026-10-20`n`n- A fixture change."
FixtureFile (Join-Path $seed 'scripts\Build-WindowsInstaller.ps1') "Write-Output 'INSTALLER_STARTED'; exit 17"
# The fixture never contacts the Store or submits a package.
FixtureFile (Join-Path $seed 'store\Submit-StoreRelease.ps1') 'param($ProductId, $PackageUrl, [switch]$PreflightOnly); if (-not $PreflightOnly) { throw "STORE_SUBMISSION_MUST_NOT_RUN" }; Write-Output "STORE_PREFLIGHT"'
# The package repository check lives beside the checkout, so the fixture has one that answers without the network.
FixtureFile (Join-Path $scratch 'killertools-apt\Test-PublishReady.ps1') "Write-Output 'APT_PREFLIGHT'"
Git $seed @('-c', 'protocol.file.allow=always', 'submodule', 'add', '--quiet', $engine, 'dependencies/KillerTools')
Git $seed @('add', '.')
Git $seed @('commit', '--quiet', '-m', 'Fixture release inputs')
Git $scratch @('clone', '--bare', '--quiet', $seed, $remote)
Git $scratch @('-c', 'protocol.file.allow=always', 'clone', '--recurse-submodules', '--quiet', $remote, $checkout)
Git $checkout @('config', 'user.name', $authorName)
Git $checkout @('config', 'user.email', $authorEmail)

# Runs a release with SimplySign open and a dotnet that fails. Before can replace either one. Its error output is part of
# the result, not a failure of this test.
function Invoke-Release([string]$Mode, [string]$Before = '', [string]$In = $checkout) {
    $ErrorActionPreference = 'Continue'
    $output = & pwsh -NoProfile -ExecutionPolicy Bypass -Command @"
function global:dotnet { Write-Output 'BUILD_STARTED'; `$global:LASTEXITCODE = 17 }
function global:Get-Process { 'SimplySignDesktop' }
$Before
& '$In\release.ps1' $Mode -ArtifactRoot '$scratch\output'
"@ 2>&1
    [pscustomobject]@{ Exit = $LASTEXITCODE; Text = ($output | ForEach-Object { "$_" }) -join "`n" }
}

$script:failed = 0
function Check([string]$Name, $Result, [string[]]$Says = @(), [string[]]$Never = @()) {
    $wrong = @(
        if ($Result.Exit -ne 1) { "it ended with exit code $($Result.Exit), expected 1" }
        foreach ($text in $Says) { if (-not $Result.Text.Contains($text)) { "it never said: $text" } }
        foreach ($text in @($Never) + 'STORE_SUBMISSION_MUST_NOT_RUN') { if ($Result.Text.Contains($text)) { "it should not have said: $text" } }
    )
    if (-not $wrong.Count) { Write-Output "PASS: $Name"; return }
    $script:failed++
    Write-Output "FAIL: $Name`n  $($wrong -join "`n  ")`n$($Result.Text -replace '(?m)^', '    | ')"
}

# Commits a changelog, sends it to the fixture's own remote and saves the test result for that commit.
$record = Join-Path $checkout '.git\killer-test-pass'
function Save-Changelog([string]$Heading) {
    FixtureFile (Join-Path $checkout 'CHANGELOG.md') "## [0.6.0] - $Heading`n`n- A fixture change."
    Git $checkout @('commit', '--quiet', '--allow-empty', '-am', "Fixture changelog $Heading")
    Git $checkout @('push', '--quiet', 'origin', 'main')
    [IO.File]::WriteAllText($record, (& git.exe -C $checkout rev-parse HEAD))
}

$early = 'BUILD_STARTED', 'STORE_PREFLIGHT', 'APT_PREFLIGHT'
Save-Changelog '2026-10-20'
Check 'an unsigned build is refused outside a rehearsal' (Invoke-Release '-SkipSign') -Says '-SkipSign needs -DryRun' -Never $early
Check 'SimplySign has to be open' (Invoke-Release '-DryRun' -Before 'function global:Get-Process { }') -Says 'SimplySign Desktop is not running' -Never $early
Remove-Item -LiteralPath $record
Check 'a missing test result stops it' (Invoke-Release '-DryRun -SkipSign') -Says 'There is no saved test result' -Never $early
Save-Changelog '2026-10-20'

$result = Invoke-Release '-DryRun'
Check 'a ready checkout gets through every check before the first dotnet command' $result -Says 'STORE_PREFLIGHT', 'APT_PREFLIGHT', 'BUILD_STARTED'
Check '-SkipStore leaves the Store alone' (Invoke-Release '-DryRun -SkipStore') -Says 'APT_PREFLIGHT', 'BUILD_STARTED' -Never 'STORE_PREFLIGHT'
Check 'an unsigned rehearsal leaves the Store alone' (Invoke-Release '-DryRun -SkipSign') -Says 'APT_PREFLIGHT', 'BUILD_STARTED' -Never 'STORE_PREFLIGHT'

# The dash check stops the release when git grep cannot run, instead of passing because it found nothing.
$grep = "function global:git { if (`$args[0] -eq 'grep') { [Console]::Error.WriteLine('fatal: fixture grep failure'); `$global:LASTEXITCODE = 128; return }; & git.exe @args }"
Check 'a dash check that cannot run stops it' (Invoke-Release '-DryRun -SkipSign' -Before $grep) -Says 'could not search the files for en and em dashes' -Never 'BUILD_STARTED'

$report = Join-Path $scratch 'report.json'
$list = "function global:dotnet { if (`$args -contains 'list') { Get-Content -LiteralPath '$report' }; `$global:LASTEXITCODE = 0 }"
FixtureFile $report '{"version":1,"projects":[{"path":"KillerMCP.csproj","frameworks":[{"framework":"net10.0","topLevelPackages":[{"id":"Fixture.Package","resolvedVersion":"1.0.0","vulnerabilities":[{"severity":"High","advisoryurl":"https://example.invalid/advisory"}]}]}]}]}'
Check 'a vulnerable package stops it' (Invoke-Release '-DryRun -SkipSign' -Before $list) -Says 'Fixture.Package' -Never 'INSTALLER_STARTED'
FixtureFile $report '{"version":1,"projects":[{"path":"KillerMCP.csproj"}]}'
Check 'safe packages let the build start, and a failed build stops it' (Invoke-Release '-DryRun -SkipSign' -Before $list) -Says 'INSTALLER_STARTED', 'installer build failed'

$bare = Join-Path $scratch 'no-engine'
Git $scratch @('clone', '--quiet', $remote, $bare)
Check 'a missing engine stops it' (Invoke-Release '-DryRun -SkipSign' -In $bare) -Says 'git submodule update --init' -Never $early
$inner = Join-Path $checkout 'dependencies\KillerTools'
Git $inner @('-c', "user.name=$authorName", '-c', "user.email=$authorEmail", 'commit', '--quiet', '--allow-empty', '-m', 'Fixture engine change')
Check 'an engine off its pinned commit stops it' (Invoke-Release '-DryRun -SkipSign') -Says 'differs from the pinned commit' -Never $early
Git $checkout @('-c', 'protocol.file.allow=always', 'submodule', 'update', '--quiet')

foreach ($mode in '-DryRun -SkipSign', '') {
    Save-Changelog 'Unreleased'
    Check "an unreleased changelog stops it, options '$mode'" (Invoke-Release $mode) -Says 'is Unreleased' -Never 'BUILD_STARTED'
    Save-Changelog '2026-10-19'
    Check "a date that differs from the project stops it, options '$mode'" (Invoke-Release $mode) -Says 'They have to match' -Never 'BUILD_STARTED'
}
Save-Changelog '2026-10-20'
Git $checkout @('commit', '--quiet', '--allow-empty', '-m', 'Unpublished fixture change')
foreach ($mode in '-DryRun', '-DryRun -SkipSign') {
    Check "an unpublished commit stops it, options '$mode'" (Invoke-Release $mode) -Says "aren't on GitHub yet" -Never $early
}

# Lengthy Windows suites belong to Test-All, not the release path.
$testAll = Get-Content -LiteralPath (Join-Path $repository 'scripts\Test-All.ps1') -Raw
$releaseScript = Get-Content -LiteralPath (Join-Path $repository 'release.ps1') -Raw
$windowsSuites = [regex]::Matches($testAll.Substring($testAll.IndexOf('IsOSPlatform')), 'Test-[A-Za-z]+\.ps1') | ForEach-Object Value | Select-Object -Unique
foreach ($suite in $windowsSuites) {
    if ($releaseScript -match [regex]::Escape($suite)) { throw "release.ps1 still runs the regression suite $suite." }
}
Write-Output 'PASS: Windows regression suites remain separate from release.'

# A failure keeps the fixture for inspection; a pass removes it.
if ($script:failed) { throw "$script:failed release check(s) failed. The fixture is in $scratch" }
Remove-Item -LiteralPath $scratch -Recurse -Force
