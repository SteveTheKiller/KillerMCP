param([string]$Installer = '', [string]$StoreInstaller = '', [string]$PreviousSignedSetup = '', [string]$PreviousSignedInstall = '', [string]$ArtifactRoot = '', [string]$FakeCodex = '')

$ErrorActionPreference = 'Stop'
if (-not [System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)) { throw 'The KillerMCP Windows installer test requires Windows.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
. (Join-Path $PSScriptRoot 'Invoke-SetupCheck.ps1')
[xml]$hostProject = Get-Content -LiteralPath (Join-Path $root 'KillerMCP.csproj') -Raw
$releaseVersion = [string]$hostProject.Project.PropertyGroup.Version
$utf8NoBom = New-Object Text.UTF8Encoding($false)

function Write-Utf8NoBom([string]$Path, [string]$Value) {
    [IO.File]::WriteAllText($Path, $Value, $utf8NoBom)
}

if (-not $Installer) {
    $ArtifactRoot = & (Join-Path $PSScriptRoot 'Get-ArtifactRoot.ps1') -ArtifactRoot $ArtifactRoot
    & (Join-Path $PSScriptRoot 'Build-WindowsInstaller.ps1') -ArtifactRoot $ArtifactRoot
}
$setup = if ($Installer) { [IO.Path]::GetFullPath($Installer) } else { Join-Path $ArtifactRoot 'installer\KillerMCP-Setup.exe' }
if (-not $StoreInstaller) {
    $ArtifactRoot = & (Join-Path $PSScriptRoot 'Get-ArtifactRoot.ps1') -ArtifactRoot $ArtifactRoot
    $StoreInstaller = Join-Path $ArtifactRoot 'installer\KillerMCP-Store.exe'
    if (-not (Test-Path -LiteralPath $StoreInstaller -PathType Leaf)) { & (Join-Path $PSScriptRoot 'Build-WindowsInstaller.ps1') -ArtifactRoot $ArtifactRoot -Store | Out-Null }
}
$storeSetup = [IO.Path]::GetFullPath($StoreInstaller)
if (-not $FakeCodex) {
    dotnet build (Join-Path $root 'tests\KillerMCP.Clients.Checks\KillerMCP.Clients.Checks.csproj') -c Release -v:q
    if ($LASTEXITCODE -ne 0) { throw 'The fake Codex client build failed.' }
    $FakeCodex = Join-Path $root 'tests\KillerMCP.Clients.Checks\bin\Release\net10.0\KillerMCP.Clients.Checks.exe'
}
if (-not (Test-Path -LiteralPath $setup -PathType Leaf) -or -not (Test-Path -LiteralPath $storeSetup -PathType Leaf) -or -not (Test-Path -LiteralPath $fakeCodex -PathType Leaf)) { throw 'Installer test prerequisites are missing.' }

$scratch = Join-Path ([IO.Path]::GetFullPath($env:TEMP)) ('km-inst-' + [guid]::NewGuid().ToString('N').Substring(0, 12))
$installed = Join-Path $scratch 'Installed'
$codexState = Join-Path $scratch 'codex-state.json'
$previous = @{}
$names = @('CLAUDE', 'CURSOR', 'COPILOT', 'GEMINI', 'ANTIGRAVITY', 'WINDSURF', 'CLAUDE_DESKTOP')
$variables = @('KILLERMCP_TEST_INSTALL_ROOT', 'KILLERMCP_TEST_RUNTIME', 'KILLERMCP_FAKE_CODEX_STATE', 'KILLERMCP_TOOL_CALL_LOG', 'CODEX_CLI_PATH', 'KILLERMCP_UPDATE_CACHE', 'KILLERMCP_UPDATE_API', 'KILLERMCP_NOTIFIER', 'KILLERMCP_TEST_UPDATE_API', 'KILLERMCP_FAKE_CODEX_HANG', 'KILLERMCP_TEST_CONFIGURE_TIMEOUT_MS') + ($names | ForEach-Object { "KILLERMCP_TEST_${_}_CONFIG" })
foreach ($name in $variables) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
$success = $false

try {
    New-Item -ItemType Directory -Path $scratch -Force | Out-Null
    $env:KILLERMCP_TEST_INSTALL_ROOT = $installed
    $env:KILLERMCP_TOOL_CALL_LOG = Join-Path $scratch 'tool-calls.jsonl'
    $env:KILLERMCP_FAKE_CODEX_STATE = $codexState
    $env:CODEX_CLI_PATH = $fakeCodex
    # Installed hosts started by this test must not reach the real release API, cache or update window.
    $env:KILLERMCP_UPDATE_CACHE = Join-Path $scratch 'update-status.json'
    $env:KILLERMCP_UPDATE_API = 'https://127.0.0.1:9/no-release'
    $env:KILLERMCP_NOTIFIER = Join-Path $scratch 'no-notifier.exe'
    foreach ($name in $names) {
        $path = Join-Path $scratch "$name\settings.json"
        New-Item -ItemType Directory -Path (Split-Path $path) -Force | Out-Null
        Write-Utf8NoBom $path '{"preservedSetting":"keep"}'
        [Environment]::SetEnvironmentVariable("KILLERMCP_TEST_${name}_CONFIG", $path)
    }

    # The regular setup uses the installed .NET 10 runtime and refuses a silent install without it.
    # The Microsoft Store installs silently on machines without .NET 10, so its setup carries its own runtime.
    # These checks use their own root so their uninstall entry never meets the migration fixtures below.
    $freshRoot = Join-Path $scratch ('f-' + [guid]::NewGuid().ToString('N').Substring(0, 12))
    $freshInstalled = Join-Path $freshRoot 'Installed'
    $freshKey = 'HKCU:\Software\KillerMCP\InstallerTests\' + (Split-Path $freshRoot -Leaf)
    $env:KILLERMCP_TEST_INSTALL_ROOT = $freshInstalled
    $env:KILLERMCP_TEST_RUNTIME = '0'
    $refused = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($refused.ExitCode -ne 10 -or (Test-Path -LiteralPath $freshInstalled)) { throw "The regular setup returned $($refused.ExitCode) instead of 10 without .NET 10, or installed anyway." }
    $storeError = Join-Path $scratch 'store-install.stderr.txt'
    $noRuntime = Invoke-SetupCheck -FilePath $storeSetup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden -RedirectStandardError $storeError
    if ($noRuntime.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $freshKey)) { throw "Silent Store setup failed with exit code $($noRuntime.ExitCode) when .NET 10 was unavailable: $([IO.File]::ReadAllText($storeError))" }
    $hostConfig = Get-Content -LiteralPath (Join-Path $freshInstalled 'KillerMCP.runtimeconfig.json') -Raw | ConvertFrom-Json
    if ($hostConfig.runtimeOptions.framework -or $hostConfig.runtimeOptions.frameworks -or -not $hostConfig.runtimeOptions.includedFrameworks) { throw 'The installed host still depends on a shared .NET runtime.' }
    foreach ($runtimeFile in @('hostfxr.dll', 'coreclr.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $freshInstalled $runtimeFile) -PathType Leaf)) { throw "The installed host is missing its bundled $runtimeFile." }
    }
    $env:DOTNET_ROOT = Join-Path $scratch 'no-dotnet'
    node (Join-Path $PSScriptRoot 'Test-NativePackage.mjs') $freshInstalled
    if ($LASTEXITCODE -ne 0) { throw 'The installed host did not run on its bundled runtime.' }
    Remove-Item Env:DOTNET_ROOT
    $uninstallFresh = Invoke-SetupCheck -FilePath $storeSetup -ArgumentList '/uninstall', '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($uninstallFresh.ExitCode -ne 0 -or (Test-Path -LiteralPath $freshInstalled) -or (Test-Path -LiteralPath "$freshInstalled-Setup.exe") -or (Test-Path -LiteralPath $freshKey)) { throw 'Silent uninstall did not remove the self-contained installation.' }
    foreach ($name in $names) { Write-Utf8NoBom ([Environment]::GetEnvironmentVariable("KILLERMCP_TEST_${name}_CONFIG")) '{"preservedSetting":"keep"}' }
    $env:KILLERMCP_TEST_INSTALL_ROOT = $installed

    $env:KILLERMCP_TEST_RUNTIME = '1'
    $setupCopy = "$installed-Setup.exe"
    $uninstallKey = 'HKCU:\Software\KillerMCP\InstallerTests\' + (Split-Path $scratch -Leaf)
    # Exercise a fresh native install, then reinstall over stale native uninstall metadata.
    foreach ($pass in 1..2) {
        $install = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
        if ($install.ExitCode -ne 0) { throw "Installer pass $pass failed with exit code $($install.ExitCode): $($install.Error)" }
        node (Join-Path $PSScriptRoot 'Test-NativePackage.mjs') $installed
        if ($LASTEXITCODE -ne 0) { throw "Installed runtime check failed on pass $pass." }
        if ($pass -eq 1) {
            # Setup repairs an unsigned copy's entry only when the last number of the recorded version is not
            # above its own. A signed copy has no such limit, and the signed upgrade check below covers it.
            New-ItemProperty -Path $uninstallKey -Name DisplayVersion -Value '0.9.0' -PropertyType String -Force | Out-Null
            New-ItemProperty -Path $uninstallKey -Name SetupSha256 -Value 'STALE' -PropertyType String -Force | Out-Null
        }
    }

    # An unattended update connects no app that doesn't have KillerMCP, and leaves the connected ones connected.
    $cursorConnected = [IO.File]::ReadAllText($env:KILLERMCP_TEST_CURSOR_CONFIG)
    Write-Utf8NoBom $env:KILLERMCP_TEST_CURSOR_CONFIG '{"preservedSetting":"keep"}'
    $update = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($update.ExitCode -ne 0) { throw "The unattended update failed with exit code $($update.ExitCode): $($update.Error)" }
    if ([IO.File]::ReadAllText($env:KILLERMCP_TEST_CURSOR_CONFIG) -ne '{"preservedSetting":"keep"}') { throw 'An unattended update connected an app by itself.' }
    if (-not (Get-Content -LiteralPath $env:KILLERMCP_TEST_WINDSURF_CONFIG -Raw | ConvertFrom-Json).mcpServers.killermcp) { throw 'An unattended update disconnected an app.' }
    Write-Utf8NoBom $env:KILLERMCP_TEST_CURSOR_CONFIG $cursorConnected

    $runningStart = [Diagnostics.ProcessStartInfo]::new((Join-Path $installed 'KillerMCP.exe'))
    $runningStart.UseShellExecute = $false
    $runningStart.CreateNoWindow = $true
    $runningStart.RedirectStandardInput = $true
    $runningStart.RedirectStandardOutput = $true
    $runningStart.RedirectStandardError = $true
    $runningHosts = @()
    try {
        foreach ($connection in 1..3) {
            $runningHost = [Diagnostics.Process]::new()
            $runningHost.StartInfo = $runningStart
            if (-not $runningHost.Start()) { throw 'The installed MCP host did not start for the active-process reinstall test.' }
            $runningHosts += $runningHost
        }
        Start-Sleep -Milliseconds 500
        if (@($runningHosts | Where-Object HasExited).Count -ne 0) { throw 'An installed MCP host exited before the active-process reinstall test.' }
        # Updates can inherit the installation folder as their working directory.
        $reinstall = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -WorkingDirectory $installed -Wait -PassThru -WindowStyle Hidden
        if ($reinstall.ExitCode -ne 0 -or @($runningHosts | Where-Object { -not $_.HasExited }).Count -ne 0) { throw "Reinstall did not close every active MCP host and replace its working directory (exit $($reinstall.ExitCode))." }
    }
    finally {
        foreach ($runningHost in $runningHosts) {
            if (-not $runningHost.HasExited) { $runningHost.Kill() }
            $runningHost.Dispose()
        }
    }

    $entry = Get-ItemProperty -LiteralPath $uninstallKey
    if (-not (Test-Path -LiteralPath $setupCopy -PathType Leaf) -or $entry.DisplayVersion -ne $releaseVersion -or $entry.InstallLocation -ne $installed) { throw 'Installed Apps registration is incorrect.' }
    $updateRunKey = 'HKCU:\Software\KillerMCP\InstallerTests\' + (Split-Path $scratch -Leaf) + '\Run'
    $updateCommand = (Get-ItemProperty -LiteralPath $updateRunKey).'KillerMCP Update Check'
    if ($updateCommand -ne ('"' + $setupCopy + '" /check-update')) { throw 'Independent update check was not registered.' }
    $codex = Get-Content -LiteralPath $codexState -Raw | ConvertFrom-Json
    if ($codex.transport.command -ne (Join-Path $installed 'KillerMCP.exe') -or $codex.transport.args.Count -ne 0) { throw 'Codex registration is incorrect.' }
    foreach ($name in $names) {
        $path = [Environment]::GetEnvironmentVariable("KILLERMCP_TEST_${name}_CONFIG")
        $configuration = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
        if ($configuration.preservedSetting -ne 'keep' -or $configuration.mcpServers.killermcp.command -ne (Join-Path $installed 'KillerMCP.exe') -or $configuration.mcpServers.killermcp.args.Count -ne 0) { throw "$name registration is incorrect." }
    }

    $sentinel = Join-Path $installed 'user-file.txt'
    Set-Content -LiteralPath $sentinel -Value 'keep'
    $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($blocked.ExitCode -eq 0 -or -not (Test-Path -LiteralPath $sentinel)) { throw 'Reinstall did not preserve an installation folder with an extra file.' }
    Remove-Item -LiteralPath $sentinel

    $runtime = Join-Path $installed 'KillerMCP.exe'
    $runtimeBytes = [IO.File]::ReadAllBytes($runtime)
    try {
        [IO.File]::AppendAllText($runtime, 'modified')
        $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
        if ($blocked.ExitCode -eq 0) { throw 'Reinstall replaced a modified runtime file.' }
    }
    finally { [IO.File]::WriteAllBytes($runtime, $runtimeBytes) }

    $setupBytes = [IO.File]::ReadAllBytes($setupCopy)
    try {
        [IO.File]::AppendAllText($setupCopy, 'modified')
        $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
        if ($blocked.ExitCode -eq 0) { throw 'Reinstall replaced a modified setup file.' }
    }
    finally { [IO.File]::WriteAllBytes($setupCopy, $setupBytes) }

    # A setup copy that was deleted or quarantined must not block reinstalling, but an entry for another folder is not adopted.
    Remove-Item -LiteralPath $setupCopy
    Set-ItemProperty -LiteralPath $uninstallKey -Name InstallLocation -Value 'C:\Elsewhere\KillerMCP'
    try {
        $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
        if ($blocked.ExitCode -eq 0) { throw 'Setup adopted an uninstall entry for a different folder.' }
    }
    finally { Set-ItemProperty -LiteralPath $uninstallKey -Name InstallLocation -Value $installed }
    $recovered = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($recovered.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $setupCopy -PathType Leaf) -or (Get-ItemProperty -LiteralPath $uninstallKey).SetupSha256 -ne (Get-FileHash -LiteralPath $setupCopy -Algorithm SHA256).Hash) { throw "Setup could not reinstall after its setup copy went missing (exit $($recovered.ExitCode))." }

    # A backup that an earlier upgrade could not remove is cleared by the next install.
    $leftoverBackup = "$installed.previous-test"
    Copy-Item -LiteralPath $installed -Destination $leftoverBackup -Recurse
    $install = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($install.ExitCode -ne 0 -or (Test-Path -LiteralPath $leftoverBackup)) { throw "Install did not remove a backup an earlier upgrade left behind (exit $($install.ExitCode))." }

    # A preferences file that holds valid JSON but not an object falls back to checking for updates.
    $preferences = Join-Path $scratch 'update-preferences.json'
    Write-Utf8NoBom $preferences '[]'
    $env:KILLERMCP_TEST_UPDATE_API = 'https://127.0.0.1:9/no-release'
    $check = Invoke-SetupCheck -FilePath $setup -ArgumentList '/check-update', '/silent' -Wait -PassThru -WindowStyle Hidden
    Remove-Item -LiteralPath $preferences
    if ($check.ExitCode -ne 0) { throw "The update check failed on a preferences file that is not an object (exit $($check.ExitCode))." }

    # A client configuration that stops responding is ended at the time limit, Codex with it, and the
    # previous installation stays in place.
    $env:KILLERMCP_FAKE_CODEX_HANG = '1'
    $env:KILLERMCP_TEST_CONFIGURE_TIMEOUT_MS = '3000'
    $hungStarted = [Diagnostics.Stopwatch]::StartNew()
    try { $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden }
    finally { $env:KILLERMCP_FAKE_CODEX_HANG = $null; $env:KILLERMCP_TEST_CONFIGURE_TIMEOUT_MS = $null }
    $hungSeconds = $hungStarted.Elapsed.TotalSeconds
    $leftCodex = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $fakeCodex })
    $leftCodex | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
    if ($blocked.ExitCode -eq 0 -or $hungSeconds -gt 20 -or $leftCodex.Count -gt 0) { throw "A hung client configuration was not ended at the time limit (exit $($blocked.ExitCode), $([int]$hungSeconds) s, $($leftCodex.Count) Codex left)." }
    node (Join-Path $PSScriptRoot 'Test-NativePackage.mjs') $installed
    if ($LASTEXITCODE -ne 0) { throw 'A timed-out install did not keep the previous installation.' }

    $cursorPath = [Environment]::GetEnvironmentVariable('KILLERMCP_TEST_CURSOR_CONFIG')
    $cursorOriginal = Get-Content -LiteralPath $cursorPath -Raw
    try {
        $cursorDifferent = $cursorOriginal | ConvertFrom-Json
        $cursorDifferent.mcpServers.killermcp.command = 'C:\DifferentApp\KillerMCP.exe'
        Write-Utf8NoBom $cursorPath ($cursorDifferent | ConvertTo-Json -Depth 20)
        # One client with a different connection is skipped with a warning, and the update still installs.
        $skipped = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
        $preserved = (Get-Content -LiteralPath $cursorPath -Raw | ConvertFrom-Json).mcpServers.killermcp.command
        if ($preserved -ne 'C:\DifferentApp\KillerMCP.exe') { throw 'Reinstall replaced a different Cursor connection.' }
        if ($skipped.ExitCode -ne 0) { throw "A different Cursor connection blocked the whole install (exit $($skipped.ExitCode))." }
    }
    finally { Write-Utf8NoBom $cursorPath $cursorOriginal }

    Set-Content -LiteralPath $sentinel -Value 'keep'
    $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden
    if ($blocked.ExitCode -eq 0 -or -not (Test-Path -LiteralPath $sentinel)) { throw 'Uninstall did not preserve an installation folder with an extra file.' }
    Remove-Item -LiteralPath $sentinel

    # Agent clients keep the host running, so uninstall has to close it rather than fail partway through deleting.
    $runningHost = [Diagnostics.Process]::new()
    $runningHost.StartInfo = $runningStart
    try {
        if (-not $runningHost.Start()) { throw 'The installed MCP host did not start for the active-process uninstall test.' }
        Start-Sleep -Milliseconds 500
        if ($runningHost.HasExited) { throw 'The installed MCP host exited before the active-process uninstall test.' }
        $uninstall = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden
        if (-not $runningHost.HasExited) { throw 'Uninstall did not close the active MCP host.' }
    }
    finally {
        if (-not $runningHost.HasExited) { $runningHost.Kill() }
        $runningHost.Dispose()
    }
    if ($uninstall.ExitCode -ne 0 -or (Test-Path -LiteralPath $installed) -or (Test-Path -LiteralPath $setupCopy) -or (Test-Path -LiteralPath $uninstallKey) -or (Test-Path -LiteralPath $codexState)) { throw "KillerMCP uninstall did not remove its files and registrations (exit $($uninstall.ExitCode))." }
    if (Get-ChildItem -LiteralPath $scratch -Directory -Filter 'Installed.*') { throw 'Uninstall left a staging, backup or removal folder behind.' }
    if ((Get-ItemProperty -LiteralPath $updateRunKey -ErrorAction SilentlyContinue).'KillerMCP Update Check') { throw 'KillerMCP uninstall kept its update check.' }
    foreach ($name in $names) {
        $configuration = Get-Content -LiteralPath ([Environment]::GetEnvironmentVariable("KILLERMCP_TEST_${name}_CONFIG")) -Raw | ConvertFrom-Json
        if ($configuration.preservedSetting -ne 'keep' -or $null -ne $configuration.mcpServers.killermcp) { throw "$name was not safely disconnected." }
    }

    # Earlier versions could stop uninstalling partway and leave a folder with only some of its files.
    # Setup has to remove such a folder, and reinstall over one, without touching anything it did not install.
    foreach ($recovery in 'uninstall', 'install') {
        $install = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
        if ($install.ExitCode -ne 0) { throw "Install before the stranded-folder $recovery check failed with exit code $($install.ExitCode)." }
        $listed = @((Get-Content -LiteralPath (Join-Path $installed 'manifest.json') -Raw | ConvertFrom-Json).files.PSObject.Properties.Name | Sort-Object)
        Remove-Item -LiteralPath (Join-Path $installed ($listed[0] -replace '/', '\'))
        Remove-Item -LiteralPath (Join-Path $installed ($listed[1] -replace '/', '\'))
        $stranded = Invoke-SetupCheck -FilePath $setup -ArgumentList $(if ($recovery -eq 'uninstall') { @('/silent', '/uninstall') } else { @('/silent') }) -Wait -PassThru -WindowStyle Hidden
        if ($stranded.ExitCode -ne 0) { throw "Setup could not $recovery over a partly removed installation (exit $($stranded.ExitCode))." }
        if ($recovery -eq 'install') {
            node (Join-Path $PSScriptRoot 'Test-NativePackage.mjs') $installed
            if ($LASTEXITCODE -ne 0) { throw 'Reinstall over a partly removed installation left a broken runtime.' }
        }
        elseif (Test-Path -LiteralPath $installed) { throw 'Uninstall left a partly removed installation folder.' }
    }
    Set-Content -LiteralPath $sentinel -Value 'keep'
    $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden
    if ($blocked.ExitCode -eq 0 -or -not (Test-Path -LiteralPath $sentinel)) { throw 'Uninstall removed a file it did not install from a recovered installation.' }
    Remove-Item -LiteralPath $sentinel
    $uninstall = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden
    if ($uninstall.ExitCode -ne 0 -or (Test-Path -LiteralPath $installed)) { throw 'Final uninstall after the stranded-folder checks failed.' }

    # Windows Settings starts the installed setup copy, which cannot delete itself while it runs. It moves out of
    # the way, and the next install deletes the file it left. A test install keeps that file in its own folder.
    $leftovers = { @(Get-ChildItem -LiteralPath $scratch -File -Filter 'KillerMCP-Setup-removed-*.exe') }
    $install = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($install.ExitCode -ne 0) { throw "Install before the setup copy checks failed with exit code $($install.ExitCode)." }
    $uninstall = Invoke-SetupCheck -FilePath $setupCopy -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden
    if ($uninstall.ExitCode -ne 0 -or (Test-Path -LiteralPath $installed) -or (Test-Path -LiteralPath $setupCopy) -or (Test-Path -LiteralPath $uninstallKey)) { throw "The installed setup copy did not uninstall KillerMCP and itself (exit $($uninstall.ExitCode)): $($uninstall.Error)" }
    if ((& $leftovers).Count -ne 1) { throw "The installed setup copy left $((& $leftovers).Count) moved files instead of one." }
    $install = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($install.ExitCode -ne 0 -or (& $leftovers).Count -ne 0) { throw "The next install did not delete the moved setup copy (exit $($install.ExitCode))." }

    # A setup copy another program holds keeps its uninstall entry, so uninstalling again finishes the job.
    $holder = [IO.File]::Open($setupCopy, 'Open', 'Read', 'None')
    try { $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden }
    finally { $holder.Dispose() }
    if ($blocked.ExitCode -ne 1618 -or -not (Test-Path -LiteralPath $setupCopy) -or -not (Test-Path -LiteralPath $uninstallKey)) { throw "Uninstall did not keep the entry of a setup copy in use (exit $($blocked.ExitCode)): $($blocked.Error)" }
    $uninstall = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden
    if ($uninstall.ExitCode -ne 0 -or (Test-Path -LiteralPath $setupCopy) -or (Test-Path -LiteralPath $uninstallKey) -or (& $leftovers).Count -ne 0) { throw "A second uninstall did not finish after the setup copy was released (exit $($uninstall.ExitCode))." }

    # A setup copy without an entry or program files is replaced only when it is a signed KillerMCP release.
    Copy-Item -LiteralPath $setup -Destination $setupCopy
    [IO.File]::AppendAllText($setupCopy, 'modified')
    $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
    if ($blocked.ExitCode -eq 0 -or -not (Test-Path -LiteralPath $setupCopy) -or (Test-Path -LiteralPath $installed)) { throw 'Install replaced a stranded setup copy that is not a signed KillerMCP release.' }
    Remove-Item -LiteralPath $setupCopy
    if ($PreviousSignedSetup) {
        Copy-Item -LiteralPath $PreviousSignedSetup -Destination $setupCopy
        $install = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
        if ($install.ExitCode -ne 0 -or (& $leftovers).Count -ne 0) { throw "Install did not replace a stranded signed setup copy (exit $($install.ExitCode)): $($install.Error)" }
        $uninstall = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden
        if ($uninstall.ExitCode -ne 0) { throw "Uninstall after the stranded setup copy check failed with exit code $($uninstall.ExitCode)." }
        Write-Output 'A stranded signed setup copy was replaced.'
    }

    if ($PreviousSignedSetup -and $PreviousSignedInstall) {
        if ((Get-AuthenticodeSignature -LiteralPath $PreviousSignedSetup).Status -ne 'Valid') { throw 'The previous setup fixture is not signed and trusted.' }
        New-Item -ItemType Directory -Path $installed -Force | Out-Null
        Copy-Item -Path (Join-Path $PreviousSignedInstall '*') -Destination $installed -Recurse
        Copy-Item -LiteralPath $PreviousSignedSetup -Destination $setupCopy
        New-Item -Path $uninstallKey -Force | Out-Null
        New-ItemProperty -Path $uninstallKey -Name DisplayVersion -Value '0.3.1' -PropertyType String -Force | Out-Null
        New-ItemProperty -Path $uninstallKey -Name InstallLocation -Value $installed -PropertyType String -Force | Out-Null
        New-ItemProperty -Path $uninstallKey -Name UninstallString -Value ('"' + $setupCopy + '" /uninstall') -PropertyType String -Force | Out-Null
        New-ItemProperty -Path $uninstallKey -Name SetupSha256 -Value 'STALE' -PropertyType String -Force | Out-Null
        $previousSetupBytes = [IO.File]::ReadAllBytes($setupCopy)
        try {
            [IO.File]::AppendAllText($setupCopy, 'modified')
            $blocked = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
            if ($blocked.ExitCode -eq 0) { throw 'Upgrade accepted a modified signed previous setup.' }
        }
        finally { [IO.File]::WriteAllBytes($setupCopy, $previousSetupBytes) }
        $upgrade = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent' -Wait -PassThru -WindowStyle Hidden
        if ($upgrade.ExitCode -ne 0 -or (Get-ItemProperty -LiteralPath $uninstallKey).DisplayVersion -ne $releaseVersion) { throw 'Upgrade from a signed previous setup with a stale uninstall entry failed.' }
        $uninstall = Invoke-SetupCheck -FilePath $setup -ArgumentList '/silent', '/uninstall' -Wait -PassThru -WindowStyle Hidden
        if ($uninstall.ExitCode -ne 0 -or (Test-Path -LiteralPath $installed) -or (Test-Path -LiteralPath $setupCopy)) { throw 'Previous setup upgrade fixture did not uninstall cleanly.' }
        Write-Output 'Signed previous setup and stale uninstall entry upgrade passed.'
    }
    $success = $true
    Write-Output 'KillerMCP runtime check, Store bundled runtime, native install, reinstall, eight client registrations, MCP calls, and uninstall passed.'
}
finally {
    foreach ($name in $variables) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
    if ($success -and (Test-Path -LiteralPath $scratch)) { Remove-Item -LiteralPath $scratch -Recurse -Force }
    elseif (Test-Path -LiteralPath $scratch) { Write-Output "Installer test files retained at $scratch" }
}
