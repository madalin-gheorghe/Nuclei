[CmdletBinding()]
param([ValidateRange(30,600)][int]$TimeoutSeconds = 120,
      [switch]$SkipRuntime,
      [switch]$DirectRead,
      [switch]$DisableInterop,
      [switch]$SolverOnly,
      [switch]$Gh2Only,
      [switch]$MarkIdentity,
      [switch]$ScriptOnly,
      [switch]$ScriptControl,
      [switch]$RestoreImage,
      [string]$DisableTypes = '',
      [string]$PythonExe = 'python',
      [string]$Only = '13_Vector Fields 2',
      [string]$Gh1Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4\bin\Release\net7.0-windows'))),
      [string]$Gh2Source = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\trail-candidate\Nuclei4.GH2\bin\Release\net8.0-windows'))))
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run = Join-Path $repo ('development\gh2-validation\scratch\prototype-archive-' + [guid]::NewGuid().ToString('N'))
$gh1 = Join-Path $run 'gh1'; $gh2 = Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $gh1 'Libraries'), $gh2 | Out-Null
Get-ChildItem -LiteralPath $Gh1Source -File | Where-Object { $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)' } | Copy-Item -Destination (Join-Path $gh1 'Libraries')
Get-ChildItem -LiteralPath $Gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $gh2
if ((Get-FileHash (Join-Path $gh1 'Libraries\Nuclei4.gha')).Hash -ne (Get-FileHash (Join-Path $gh2 'Nuclei4.dll')).Hash) { throw 'Candidate GH1 and GH2 shared binaries differ.' }
$names = @($Only.Split(',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($names.Count -eq 0 -or @($names | Where-Object { $_ -match '[\\/:]' }).Count -ne 0) { throw 'Invalid archive selection.' }
$originals = @($names | ForEach-Object { Join-Path (Join-Path $repo 'examples\v4') ($_ + '.gh') })
$beforeHashes = @($originals | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 })
foreach ($file in $originals) { Copy-Item -LiteralPath $file -Destination $run }
$env:NUCLEI_GH1_PRIVATE_ROOT = $gh1
$env:NUCLEI_GH1_REGISTRY_RESULT = Join-Path $run 'gh1-identity.log'
$env:NUCLEI_GH2_IDENTITY_RESULT = Join-Path $run 'gh2-identity.log'
$env:NUCLEI_VALIDATION_TOOLS = $PSScriptRoot
$env:NUCLEI_ARCHIVE_RUN_ROOT = $run
$env:NUCLEI_ARCHIVE_ONLY = $names -join ','
$env:NUCLEI_ARCHIVE_SKIP_RUNTIME = if ($SkipRuntime) { '1' } else { '0' }
$env:NUCLEI_ARCHIVE_DIRECT_READ = if ($DirectRead) { '1' } else { '0' }
$env:NUCLEI_ARCHIVE_DISABLE_TYPES = $DisableTypes
$env:NUCLEI_ARCHIVE_DISABLE_INTEROP = if ($DisableInterop) { '1' } else { '0' }
$env:NUCLEI_ARCHIVE_SOLVER_ONLY = if ($SolverOnly) { '1' } else { '0' }
$env:NUCLEI_ARCHIVE_SCRIPT_CONTROL = if ($ScriptControl) { '1' } else { '0' }
$env:NUCLEI_ARCHIVE_SCRIPT_ONLY = if ($ScriptOnly) { '1' } else { '0' }
$env:NUCLEI_ARCHIVE_MARK_IDENTITY = if ($MarkIdentity) { '1' } else { '0' }
$env:NUCLEI_ARCHIVE_GH2_ONLY = if ($Gh2Only) { '1' } else { '0' }
$env:NUCLEI_ARCHIVE_RESTORE_IMAGE = if ($RestoreImage) { '1' } else { '0' }
$probeSource=Join-Path $repo 'development\gh2-validation\scratch\field-prototype-plugin\bin\Release\net8.0-windows\FieldPrototypeProbe.rhp'
$probeCopy=Join-Path $run 'FieldPrototypeProbe.rhp'
Copy-Item -LiteralPath $probeSource -Destination $probeCopy
$include = Join-Path $env:APPDATA 'Grasshopper2\Settings\CustomPluginInclude.txt'
$before = [IO.File]::ReadAllBytes($include)
$summary = @{ status = 'blocked'; run = $run; scope = 'prototype-assisted selected working-copy conversion and bounded diagnostics; not full parity';
    originals = @($beforeHashes | ForEach-Object { @{ path = $_.Path; sha256 = $_.Hash } });
    candidate = (Get-FileHash (Join-Path $gh2 'Nuclei4.GH2.rhp') -Algorithm SHA256).Hash; prototype = (Get-FileHash -LiteralPath $probeCopy -Algorithm SHA256).Hash;
    replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -TimeoutSeconds $TimeoutSeconds -PythonExe `"$PythonExe`" -Only `"$Only`" -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`"$(if ($SkipRuntime) { ' -SkipRuntime' })$(if ($DirectRead) { ' -DirectRead' })$(if ($DisableInterop) { ' -DisableInterop' })$(if ($SolverOnly) { ' -SolverOnly' })$(if ($RestoreImage) { ' -RestoreImage' })$(if ($Gh2Only) { ' -Gh2Only' })$(if ($MarkIdentity) { ' -MarkIdentity' })$(if ($ScriptOnly) { ' -ScriptOnly' })$(if ($ScriptControl) { ' -ScriptControl' })$(if ($DisableTypes) { ' -DisableTypes "' + $DisableTypes + '"' })" }
try {
    [IO.File]::WriteAllText($include, (Join-Path $gh2 'Nuclei4.GH2.rhp') + [Environment]::NewLine + $probeCopy + [Environment]::NewLine)
    function ScriptCommand([string]$name) { return '-_RunPythonScript ' + (Join-Path $PSScriptRoot $name) + ' _Enter ' }
    $macro = (ScriptCommand 'gh1_prepare.py') + '_Grasshopper ' + (ScriptCommand 'gh1_registry.py') + '_GH2 ' + (ScriptCommand 'gh2_identity.py') + (ScriptCommand 'gh2_archive_pilot.py') + '_-Exit _Enter'
    $process = Start-Process -FilePath 'C:\Program Files\Rhino 9\System\Rhino.exe' -ArgumentList @('/scheme=NucleiGh2ArchiveProbe','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
    $summary.pid = $process.Id
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
        $summary.reason = 'Runner-owned Rhino timed out'
        $progressPath = Join-Path $run 'progress.txt'
        if (Test-Path $progressPath) { $summary.lastStage = [IO.File]::ReadAllText($progressPath) }
        $summary.completedCases = @(Get-ChildItem -LiteralPath $run -Filter 'case-*.json' -File | ForEach-Object { $_.FullName })
    } elseif (Test-Path (Join-Path $run 'archive-pilot.json')) {
        $summary.pilot = Get-Content -Raw (Join-Path $run 'archive-pilot.json') | ConvertFrom-Json
        $summary.status = $summary.pilot.status
        if ($summary.status -eq 'converted_unverified' -and $names -contains '01_Slime Intro') {
            $topologyText = & $PythonExe (Join-Path $PSScriptRoot 'compare_slime_topology.py') $run | Out-String
            [IO.File]::WriteAllText((Join-Path $run 'slime-topology.json'), $topologyText)
            $summary.slimeTopology = ($topologyText | ConvertFrom-Json).status
        }
        if (-not $SkipRuntime -and @($summary.pilot.cases | Where-Object { $null -eq $_.PSObject.Properties['gh1_input_fields'] -or $null -eq $_.PSObject.Properties['gh2_input_fields'] }).Count -eq 0) {
            $fieldsText = & $PythonExe (Join-Path $PSScriptRoot 'compare_archive_fields.py') $run | Out-String
            [IO.File]::WriteAllText((Join-Path $run 'input-fields-comparison.json'), $fieldsText)
            $summary.inputFields = ($fieldsText | ConvertFrom-Json).status
        }
        $summary.firstUnrun = 'verify loaded identities, original endpoints, saved/reopened topology and bounded nonempty solves'
    } else { $summary.reason = 'Missing archive pilot result' }
} catch { $summary.status = 'blocked'; $summary.reason = $_.Exception.ToString() }
finally {
    $cleanupLog = Join-Path $run 'runner-cleanup.log'
    Add-Content -LiteralPath $cleanupLog -Value 'restoring discovery'
    [IO.File]::WriteAllBytes($include, $before)
    if (-not [Linq.Enumerable]::SequenceEqual([byte[]][IO.File]::ReadAllBytes($include), [byte[]]$before)) { $summary.status = 'blocked'; $summary.reason = 'GH2 discovery restoration failed.' }
    Add-Content -LiteralPath $cleanupLog -Value 'checking original hashes'
    $afterHashes = @($originals | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 })
    for ($i = 0; $i -lt $beforeHashes.Count; $i++) {
        if ($beforeHashes[$i].Hash -ne $afterHashes[$i].Hash) { $summary.status = 'blocked'; $summary.reason = 'An original archive changed during the pilot.' }
    }
    Add-Content -LiteralPath $cleanupLog -Value 'writing summary'
    Add-Content -LiteralPath $cleanupLog -Value 'preparing summary data'
    if ($summary.ContainsKey('reason') -and $summary.reason -eq 'Runner-owned Rhino timed out') {
        $serializable = @{ status = $summary.status; reason = $summary.reason; run = $run; candidate = $summary.candidate;
            lastStage = if ($summary.ContainsKey('lastStage')) { $summary.lastStage } else { 'unknown' };
            completedCases = if ($summary.ContainsKey('completedCases')) { $summary.completedCases } else { @() }; originals = $summary.originals; replay = $summary.replay }
    } else { $serializable = $summary }
    Add-Content -LiteralPath $cleanupLog -Value 'serializing summary data'
    $summaryJson = ConvertTo-Json -InputObject $serializable -Depth 12
    Add-Content -LiteralPath $cleanupLog -Value 'saving summary data'
    [IO.File]::WriteAllText((Join-Path $run 'summary.json.tmp'), $summaryJson, [Text.Encoding]::UTF8)
    Move-Item -LiteralPath (Join-Path $run 'summary.json.tmp') -Destination (Join-Path $run 'summary.json')
    Write-Output "Summary: $(Join-Path $run 'summary.json')"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'converted_unverified') { exit 2 }
