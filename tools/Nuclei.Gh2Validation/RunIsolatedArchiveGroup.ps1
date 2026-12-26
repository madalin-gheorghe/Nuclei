[CmdletBinding()]
param(
 [Parameter(Mandatory=$true)][string]$Only,
 [Parameter(Mandatory=$true)][string]$Gh1Source,
 [Parameter(Mandatory=$true)][string]$Gh2Source,
 [ValidateRange(60,600)][int]$TimeoutSeconds=180,
 [ValidateRange(256,16384)][int]$MaxPrivateMiB=4096,
 [switch]$SkipRuntime,
 [switch]$MarkIdentity,
 [string]$RhinoExe='C:\Program Files\Rhino 9\System\Rhino.exe'
)
$ErrorActionPreference='Stop'; Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run=Join-Path $repo ('development\gh2-validation\scratch\isolated-archive-group-'+[guid]::NewGuid().ToString('N'))
$profile=Join-Path $run 'profile';$gh1=Join-Path $run 'gh1';$gh2=Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $profile 'roaming\Settings'),(Join-Path $gh1 'Libraries'),$gh2 | Out-Null
$watch=[Diagnostics.Stopwatch]::StartNew()
$summary=@{status='blocked';run=$run;scope='grouped archives in one isolated GH2 profile pilot';case=$Only;
 limitations='One owned process per group; case exceptions may continue only after clean document baseline; runtime and source-to-converted acceptance separate.';
 replay="powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Only `"$Only`" -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`" -TimeoutSeconds $TimeoutSeconds -MaxPrivateMiB $MaxPrivateMiB$(if($SkipRuntime){' -SkipRuntime'})$(if($MarkIdentity){' -MarkIdentity'}) -RhinoExe `"$RhinoExe`""}
try {
 if(@(Get-Process -Name Rhino -ErrorAction SilentlyContinue).Count){throw 'Existing Rhino process detected; preserve it.'}
 $names=@($Only.Split(',') | ForEach-Object {$_.Trim()} | Where-Object {$_})
 if($names.Count -lt 1 -or $names.Count -gt 4 -or @($names | Where-Object {$_ -match '[\\/:]'}).Count -ne 0 -or @($names | Select-Object -Unique).Count -ne $names.Count){throw 'Select one to four unique archive base names.'}
 if($MarkIdentity -and ($names.Count -ne 1 -or $names[0] -ne '10_Attractor Curves 1')){throw 'Identity marker requires a separate example 10 run.'}
 $sources=@($names | ForEach-Object {Join-Path $repo ("examples\v4\$_.gh")})
 $before=@($sources | ForEach-Object {Get-FileHash -LiteralPath $_ -Algorithm SHA256})
 $summary.originals=@($before | ForEach-Object {@{path=$_.Path;sha256=$_.Hash}})
 foreach($source in $sources){Copy-Item -LiteralPath $source -Destination $run}
 Get-ChildItem -LiteralPath $Gh1Source -File | Where-Object { $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)' } | Copy-Item -Destination (Join-Path $gh1 'Libraries')
 Get-ChildItem -LiteralPath $Gh2Source -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $gh2
 $shared=(Get-FileHash (Join-Path $gh2 'Nuclei4.dll') -Algorithm SHA256).Hash
 $gpu=(Get-FileHash (Join-Path $gh2 'Nuclei4.Gpu.D3D11.dll') -Algorithm SHA256).Hash
 $candidate=(Get-FileHash (Join-Path $gh2 'Nuclei4.GH2.rhp') -Algorithm SHA256).Hash
 if($candidate -ne 'FD3E82096DD23C9C4766CBB615F137B4BBDD0D9672F81D61F57742033AE90F3C' -or $shared -ne '20279EBFBB08A1AD0E59BEB86517D91F841C5983EFDB8DABA6768684BC46F1B7' -or $gpu -ne '47535550F543ECACF579A686AE1E6AF9C2CF42523E26B5BD47B742A8B45A922D'){throw 'Candidate identity differs from FD3E/20279/4753.'}
 if((Get-FileHash (Join-Path $gh1 'Libraries\Nuclei4.gha') -Algorithm SHA256).Hash -ne $shared -or (Get-FileHash (Join-Path $gh1 'Libraries\Nuclei4.Gpu.D3D11.dll') -Algorithm SHA256).Hash -ne $gpu){throw 'GH1/GH2 shared binary identity differs.'}
 $summary.candidate=$candidate;$summary.shared=$shared;$summary.gpu_binary=$gpu
 $env:NUCLEI_GH2_TEST_PROFILE=$profile;$env:NUCLEI_GH2_TEST_TOOLS=$PSScriptRoot;$env:NUCLEI_GH2_TEST_PLUGIN=Join-Path $gh2 'Nuclei4.GH2.rhp'
 $env:NUCLEI_GH1_PRIVATE_ROOT=$gh1;$env:NUCLEI_GH1_REGISTRY_RESULT=Join-Path $run 'gh1-identity.log';$env:NUCLEI_GH2_IDENTITY_RESULT=Join-Path $run 'gh2-identity.log'
 $env:NUCLEI_VALIDATION_TOOLS=$PSScriptRoot;$env:NUCLEI_ARCHIVE_RUN_ROOT=$run;$env:NUCLEI_ARCHIVE_ONLY=$names -join ','
 $env:NUCLEI_ARCHIVE_SKIP_RUNTIME=if($SkipRuntime){'1'}else{'0'};$env:NUCLEI_ARCHIVE_MARK_IDENTITY=if($MarkIdentity){'1'}else{'0'}
 $env:NUCLEI_ARCHIVE_DIRECT_READ='1';$env:NUCLEI_ARCHIVE_DISABLE_TYPES='';$env:NUCLEI_ARCHIVE_DISABLE_INTEROP='0';$env:NUCLEI_ARCHIVE_SOLVER_ONLY='0';$env:NUCLEI_ARCHIVE_SCRIPT_CONTROL='0';$env:NUCLEI_ARCHIVE_SCRIPT_ONLY='0';$env:NUCLEI_ARCHIVE_GH2_ONLY='0';$env:NUCLEI_ARCHIVE_RESTORE_IMAGE='0'
 [IO.File]::WriteAllText((Join-Path $profile 'roaming\Settings\CustomPluginInclude.txt'),$env:NUCLEI_GH2_TEST_PLUGIN+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))
 $script=Join-Path $PSScriptRoot 'isolated_archive_group_bootstrap.py';$macro='-_RunPythonScript '+$script+' _Enter'
 $process=Start-Process -FilePath $RhinoExe -ArgumentList @('/scheme=NucleiGh2IsolatedArchive','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
 $summary.pid=$process.Id
 $deadline=[DateTime]::UtcNow.AddSeconds($TimeoutSeconds);$peak=[int64]0;$terminated=$false
 while(-not $process.WaitForExit(500)) {
  $process.Refresh();$current=[int64]$process.PrivateMemorySize64;if($current -gt $peak){$peak=$current}
  if($current -gt [int64]$MaxPrivateMiB*1MB){Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue;$summary.reason='Owned Rhino exceeded private memory limit';$terminated=$true;break}
  if([DateTime]::UtcNow -gt $deadline){Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue;$summary.reason='Owned Rhino timed out';$terminated=$true;break}
 }
 $summary.peak_sampled_private_bytes=$peak
 if($terminated -and (Test-Path (Join-Path $run 'progress.txt'))){$summary.lastStage=[IO.File]::ReadAllText((Join-Path $run 'progress.txt'))}
 if(-not $terminated -and (Test-Path (Join-Path $run 'archive-pilot.json'))) {
  $pilot=Get-Content (Join-Path $run 'archive-pilot.json') -Raw | ConvertFrom-Json
  if((Test-Path (Join-Path $profile 'dispatch-error.json')) -or -not (Test-Path (Join-Path $run 'identity-verified-pre.json')) -or -not (Test-Path (Join-Path $run 'identity-verified-post.json'))){$summary.status='blocked';$summary.reason='Assembly identity verification incomplete or dispatch failed'}
  else {$summary.status=$pilot.status}
  $summary.firstUnrun='independent ordered topology, saved inputs and bounded runtime acceptance'
 } elseif(-not $terminated) {$summary.reason='Archive result missing; inspect profile preflight and dispatch errors'}
 $summary.case_results=@()
 foreach($name in $names) {
  $casePath=Join-Path $run ("case-$name.json")
  if(Test-Path -LiteralPath $casePath) {
   $c=Get-Content -LiteralPath $casePath -Raw | ConvertFrom-Json
   $summary.case_results+=@{name=$name;status=$c.status;path=$casePath;elapsed_seconds=$c.elapsed_seconds}
  } else {$summary.case_results+=@{name=$name;status='unrun';path=$null}}
 }
 $remaining=@($summary.case_results | Where-Object {$_.status -eq 'unrun'} | ForEach-Object {$_.name})
 if($remaining.Count -gt 0){$summary.next_replay=$summary.replay.Replace("-Only `"$Only`"", "-Only `"$($remaining -join ',')`"")}
 for($i=0;$i -lt $sources.Count;$i++){if((Get-FileHash -LiteralPath $sources[$i] -Algorithm SHA256).Hash -ne $before[$i].Hash){$summary.status='blocked';$summary.reason='Original archive hash changed'}}
} catch {$summary.reason=$_.Exception.ToString()}
finally {
 $watch.Stop();$summary.elapsed_seconds=$watch.Elapsed.TotalSeconds
 [IO.File]::WriteAllText((Join-Path $run 'summary.json'),(ConvertTo-Json $summary -Depth 10),[Text.UTF8Encoding]::new($false))
 Write-Output "Summary: $(Join-Path $run 'summary.json')";Write-Output "Replay: $($summary.replay)"
}
if($summary.status -ne 'converted_unverified'){exit 2}
