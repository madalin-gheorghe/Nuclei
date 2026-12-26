[CmdletBinding()]
param(
 [Parameter(Mandatory=$true)][string]$TinyPairSummary,
 [Parameter(Mandatory=$true)][string]$Gh1Source,
 [Parameter(Mandatory=$true)][string]$Gh2Source,
 [ValidateRange(0,17)][int]$Offset=0,
 [ValidateRange(1,18)][int]$MaxCases=2,
 [ValidateRange(60,600)][int]$TimeoutSeconds=180,
 [ValidateRange(256,16384)][int]$MaxPrivateMiB=4096,
 [switch]$SkipRuntime
)
$ErrorActionPreference='Stop';Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run=Join-Path $repo ('development\gh2-validation\scratch\isolated-archive-batch-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $run | Out-Null
$watch=[Diagnostics.Stopwatch]::StartNew()
$names=@('01_Slime Intro','15_Function Voxels','13_Vector Fields 2','16_Ants Intro','06_Multiple Populations',
 '04_Growth 1','05_Growth 2','10_Attractor Curves 1','12_Vector Fields 1','14_3D Intro',
 '02_Minimizing Transport Networks Simple','03_Minimizing Transport Networks Complex','07_Gradient Map',
 '08_City Map','09_City Map + Multiple Populations','11_Attractor Curves 2','17_Ants Complex','18_Ants 3D Intro')
$summary=@{status='blocked';scope='serial isolated archive preflight; not full gate acceptance';run=$run;cases=@();offset=$Offset;
 replay="powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -TinyPairSummary `"$TinyPairSummary`" -Gh1Source `"$Gh1Source`" -Gh2Source `"$Gh2Source`" -Offset $Offset -MaxCases $MaxCases -TimeoutSeconds $TimeoutSeconds -MaxPrivateMiB $MaxPrivateMiB$(if($SkipRuntime){' -SkipRuntime'})"}
try {
 $tiny=Get-Content -LiteralPath $TinyPairSummary -Raw | ConvertFrom-Json
 if($tiny.status -ne 'pass' -or $tiny.fixture -ne 'tiny'){throw 'A passing paired tiny fixture is required before this batch.'}
 $expect=@{'Nuclei4.GH2.rhp'='FD3E82096DD23C9C4766CBB615F137B4BBDD0D9672F81D61F57742033AE90F3C';'Nuclei4.gha'='20279EBFBB08A1AD0E59BEB86517D91F841C5983EFDB8DABA6768684BC46F1B7';'Nuclei4.Gpu.D3D11.dll'='47535550F543ECACF579A686AE1E6AF9C2CF42523E26B5BD47B742A8B45A922D'}
 foreach($item in $expect.GetEnumerator()) {
  $found=@($tiny.hashes | Where-Object { [IO.Path]::GetFileName($_.path) -eq $item.Key -and $_.sha256 -eq $item.Value })
  if($found.Count -lt 1){throw "Tiny fixture binary identity missing: $($item.Key)"}
 }
 $summary.tiny_pair=(Resolve-Path -LiteralPath $TinyPairSummary).Path
 $runner=Join-Path $PSScriptRoot 'RunIsolatedArchivePilot.ps1'
 $last=[Math]::Min($names.Count,$Offset+$MaxCases)
 for($i=$Offset;$i -lt $last;$i++) {
  $args=@('-NoProfile','-ExecutionPolicy','Bypass','-File',$runner,'-Only',$names[$i],'-Gh1Source',$Gh1Source,'-Gh2Source',$Gh2Source,'-TimeoutSeconds',$TimeoutSeconds,'-MaxPrivateMiB',$MaxPrivateMiB)
  if($SkipRuntime){$args+='-SkipRuntime'}
  $output=@(& powershell.exe @args);$exit=$LASTEXITCODE
  $summaryLine=@($output | Where-Object { $_ -like 'Summary: *' })
  if($summaryLine.Count -ne 1){throw "Case $($names[$i]) did not report a unique summary."}
  $casePath=$summaryLine[0].Substring(9).Trim();$case=Get-Content -LiteralPath $casePath -Raw | ConvertFrom-Json
  $reason=if($null -ne $case.PSObject.Properties['reason']){$case.reason}else{$null}
  $summary.cases+=@{case=$names[$i];status=$case.status;summary=$casePath;elapsed_seconds=$case.elapsed_seconds;reason=$reason;exit_code=$exit}
  if($exit -ne 0 -or $case.status -ne 'converted_unverified'){$summary.first_failure=$names[$i];$summary.next_offset=$i;break}
 }
 if(-not $summary.ContainsKey('first_failure')){$summary.next_offset=$last;$summary.status=if($last -eq $names.Count){'completed_preflight'}else{'partial_preflight'}}
 if($summary.next_offset -lt $names.Count){$summary.next_replay=$summary.replay.Replace("-Offset $Offset ","-Offset $($summary.next_offset) ")}
 $summary.firstUnrun='independent topology/saved-input comparison, marker 10, and runtime/viewport/release gates'
} catch {$summary.reason=$_.Exception.ToString()}
finally {
 $watch.Stop();$summary.elapsed_seconds=$watch.Elapsed.TotalSeconds
 [IO.File]::WriteAllText((Join-Path $run 'summary.json'),(ConvertTo-Json $summary -Depth 10),[Text.UTF8Encoding]::new($false))
 Write-Output "Summary: $(Join-Path $run 'summary.json')";Write-Output "Replay: $($summary.replay)"
}
if($summary.status -notin @('partial_preflight','completed_preflight')){exit 2}
