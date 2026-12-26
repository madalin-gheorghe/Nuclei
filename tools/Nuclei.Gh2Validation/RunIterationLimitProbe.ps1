[CmdletBinding()]
param(
    [ValidateRange(60,600)][int]$TimeoutSeconds = 180,
    [string]$Gh1Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4\bin\Release\net7.0-windows'))),
    [string]$Gh2Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4.GH2\bin\Release\net8.0-windows')))
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run = Join-Path $repo ('development\gh2-validation\scratch\iteration-limit-' + [guid]::NewGuid().ToString('N'))
$gh1 = Join-Path $run 'gh1'
$gh2 = Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $gh1 'Libraries'), $gh2 | Out-Null
Get-ChildItem -LiteralPath $Gh1Source -File | Where-Object {
    $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)'
} | Copy-Item -Destination (Join-Path $gh1 'Libraries')
Get-ChildItem -LiteralPath $Gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' |
    Copy-Item -Destination $gh2
$gh1Hash = (Get-FileHash -LiteralPath (Join-Path $gh1 'Libraries\Nuclei4.gha') -Algorithm SHA256).Hash
$gh2Hash = (Get-FileHash -LiteralPath (Join-Path $gh2 'Nuclei4.dll') -Algorithm SHA256).Hash
if ($gh1Hash -ne $gh2Hash) { throw 'Staged shared GH1/GH2 binaries differ.' }
$candidate = (Get-FileHash -LiteralPath (Join-Path $gh2 'Nuclei4.GH2.rhp') -Algorithm SHA256).Hash
$env:NUCLEI_GH1_PRIVATE_ROOT = $gh1
$env:NUCLEI_GH1_REGISTRY_RESULT = Join-Path $run 'gh1-identity.log'
$env:NUCLEI_GH2_IDENTITY_RESULT = Join-Path $run 'gh2-identity.log'
$env:NUCLEI_LIMIT_RUN_ROOT = $run
$include = Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
if (-not (Test-Path -LiteralPath $include)) { throw 'GH2 discovery file is absent; probe will not create it.' }
$before = [IO.File]::ReadAllBytes($include)
$summary = @{ status = 'blocked'; run = $run; scope = 'paired bounded iteration-limit precedence';
    candidate = $candidate; shared = $gh1Hash; result = Join-Path $run 'limit-result.json';
    replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -TimeoutSeconds $TimeoutSeconds -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`"" }
try {
    [IO.File]::WriteAllText($include, (Join-Path $gh2 'Nuclei4.GH2.rhp') + [Environment]::NewLine)
    function ScriptCommand([string]$name) { return '-_RunPythonScript ' + (Join-Path $PSScriptRoot $name) + ' _Enter ' }
    $macro = (ScriptCommand 'gh1_prepare.py') + '_Grasshopper ' + (ScriptCommand 'gh1_registry.py') + '_GH2 ' + (ScriptCommand 'gh2_identity.py') + (ScriptCommand 'gh_iteration_limit_probe.py') + '_-Exit _Enter'
    $process = Start-Process -FilePath 'C:\Program Files\Rhino 9\System\Rhino.exe' -ArgumentList @('/scheme=NucleiGh2IterationLimit','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
    $summary.pid = $process.Id
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $summary.reason = 'Runner-owned Rhino timed out'
        $progress = Join-Path $run 'progress.txt'
        if (Test-Path -LiteralPath $progress) { $summary.lastStage = [IO.File]::ReadAllText($progress) }
    } elseif (Test-Path -LiteralPath $summary.result) {
        $gh1Identity = [IO.File]::ReadAllText($env:NUCLEI_GH1_REGISTRY_RESULT)
        $gh2Identity = [IO.File]::ReadAllText($env:NUCLEI_GH2_IDENTITY_RESULT)
        if ($gh1Identity.Contains('ERROR=') -or -not $gh1Identity.Contains((Join-Path $gh1 'Libraries')) -or
            $gh2Identity.Contains('ERROR=') -or -not $gh2Identity.Contains((Join-Path $gh2 'Nuclei4.GH2.rhp'))) {
            throw 'Loaded GH1/GH2 locations did not match the staged candidate; inspect identity logs.'
        }
        $capture = [IO.File]::ReadAllText($summary.result) | ConvertFrom-Json
        $summary.status = $capture.status
        $summary.cases = @($capture.cases | ForEach-Object { @{name = $_.name; status = $_.status} })
        if ($summary.status -eq 'mismatch') { $summary.firstFailure = 'Iteration-limit precedence mismatch; inspect limit-result.json.' }
        if ($summary.status -eq 'blocked') { $summary.reason = 'One or more fixture cases were blocked; inspect limit-result.json.' }
    } else { $summary.reason = 'Missing limit-result.json' }
} catch { $summary.reason = $_.Exception.ToString() }
finally {
    [IO.File]::WriteAllBytes($include, $before)
    if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include), [byte[]]$before)) {
        $summary.status = 'blocked'; $summary.reason = 'GH2 discovery restoration failed.'
    }
    $json = ConvertTo-Json -InputObject $summary -Depth 10
    [IO.File]::WriteAllText((Join-Path $run 'summary.json.tmp'), $json, [Text.Encoding]::UTF8)
    Move-Item -LiteralPath (Join-Path $run 'summary.json.tmp') -Destination (Join-Path $run 'summary.json')
    Write-Output "Summary: $(Join-Path $run 'summary.json')"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'pass') { exit 2 }
