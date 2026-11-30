param([Parameter(Mandatory=$true)][string]$ScratchRoot)
$ErrorActionPreference='Stop'
$repository=Split-Path -Parent $PSScriptRoot
$source=[IO.File]::ReadAllText((Join-Path $repository 'store\Submit-StoreRelease.ps1'))
$start=$source.IndexOf('$listingScript =')
$end=$source.IndexOf('function Read-StoreSecret', $start)
if($start -lt 0 -or $end -le $start){throw 'The updater pin must be checked before credential access.'}
$guard=[scriptblock]::Create('$PSScriptRoot=$fixtureStoreDirectory;' + $source.Substring($start,$end-$start))
$fixture=Join-Path $ScratchRoot ('store-pin-'+[guid]::NewGuid().ToString('N'))
$fixtureStoreDirectory=Join-Path $fixture 'KillerMCP\store'
$updater=Join-Path $fixture 'KillerHarness\scripts\StoreUpdate.ps1'
[IO.Directory]::CreateDirectory($fixtureStoreDirectory)|Out-Null
[IO.Directory]::CreateDirectory((Split-Path -Parent $updater))|Out-Null
[IO.File]::WriteAllText($updater,'# synthetic reviewed updater')
$pin=Join-Path $fixtureStoreDirectory 'StoreUpdate.sha256'
[IO.File]::WriteAllText($pin,(Get-FileHash $updater).Hash)
& $guard
Write-Output 'PASS matching updater is accepted before authentication.'
foreach($case in @('wrong-pin','changed-updater')) {
    if($case -eq 'wrong-pin') {
        [IO.File]::ReadAllText($pin)|Out-Null
        [IO.File]::WriteAllText($pin,('0'*64))
    } else {
        [IO.File]::ReadAllText($pin)|Out-Null
        [IO.File]::WriteAllText($pin,(Get-FileHash $updater).Hash)
        [IO.File]::AppendAllText($updater,'# changed')
    }
    $rejected=$false
    try {& $guard} catch {
        if($_.Exception.Message -notlike '*changed since it was pinned*'){throw}
        $rejected=$true
    }
    if(-not $rejected){throw ('Unreviewed updater accepted: '+$case)}
    Write-Output ('PASS '+$case+' is rejected before authentication.')
}
$helper=Join-Path (Split-Path -Parent $repository) 'KillerHarness\scripts\StoreUpdate.ps1'
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($helper,[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Shared Store updater does not parse.'}
$table=$ast.Find({param($n)$n -is [Management.Automation.Language.AssignmentStatementAst] -and $n.Left.Extent.Text -eq '$AppTable'},$true)
. ([scriptblock]::Create($table.Extent.Text))
$url='https://'+$AppTable.KillerMCP.Site+'/store/'+($AppTable.KillerMCP.Path -f '9.9.9')
if($url -ne 'https://killertools.net/store/killermcp/9.9.9/KillerMCP-Store.exe'){throw 'MCP Store configuration selected the runtime-dependent installer.'}
if((Get-FileHash $helper).Hash -ne ([IO.File]::ReadAllText((Join-Path $repository 'store\StoreUpdate.sha256'))).Trim()){throw 'Current reviewed updater and pin differ.'}
Write-Output 'PASS MCP selects its self-contained Store installer and the current reviewed updater matches its pin.'
