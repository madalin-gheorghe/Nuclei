[CmdletBinding()]
param(
 [Parameter(Mandatory=$true)][string]$ExtractedPackage,
 [ValidateRange(60,300)][int]$TimeoutSeconds=120,
 [string]$RhinoExe='C:\Program Files\Rhino 9\System\Rhino.exe'
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run=Join-Path $repo ('development\gh2-validation\scratch\staged-yak-isolated-'+[guid]::NewGuid().ToString('N'))
$profile=Join-Path $run 'profile'; $stage=Join-Path $run 'gh2'
New-Item -ItemType Directory -Force -Path (Join-Path $profile 'roaming\Settings'),$stage | Out-Null
$summary=@{status='blocked'; run=$run; scope='isolated GH2 staged Yak bytes; not an installation';
 limitations='Private GH2 redirection uses host-specific reflection; no Yak install or clean Windows account. Viewport capture requires visual inspection.';
 replay="powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -ExtractedPackage `"$ExtractedPackage`" -TimeoutSeconds $TimeoutSeconds -RhinoExe `"$RhinoExe`""}
try {
 if(@(Get-Process -Name Rhino -ErrorAction SilentlyContinue).Count){throw 'Existing Rhino process detected; preserve it.'}
 $expected=@{'Nuclei4.GH2.rhp'='A62A548F61E827A99ABBD86A519755ED409F0DCBB04E3252896DC82CE0F74759';
  'Nuclei4.dll'='E313C9BED918EEA13FAE103C9338D1CBB7BA89D2EF84709C99F6286DBD79A5C0';
  'Nuclei4.gha'='E313C9BED918EEA13FAE103C9338D1CBB7BA89D2EF84709C99F6286DBD79A5C0';
  'Nuclei4.Gpu.D3D11.dll'='A3940A899A8474238C89BC1776DBC40B9EC2178F91C879739764247A49D3C063';
  'Examples\Nuclei4_Slime_Intro.ghz'='5FED6C61DA46E116AC73794FCCDCD62AF2AAD32E558B2924290BEB46A742E00A'}
 foreach($item in $expected.GetEnumerator()) {
  $path=Join-Path $ExtractedPackage $item.Key
  if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $item.Value){throw "Package byte mismatch: $($item.Key)"}
 }
 Get-ChildItem -LiteralPath $ExtractedPackage -File | Where-Object Extension -in '.dll','.rhp','.json','.config' | Copy-Item -Destination $stage
 Copy-Item -LiteralPath (Join-Path $ExtractedPackage 'Examples\Nuclei4_Slime_Intro.ghz') -Destination $run
 $plugin=Join-Path $stage 'Nuclei4.GH2.rhp'
 $env:NUCLEI_GH2_TEST_PROFILE=$profile
 $env:NUCLEI_GH2_TEST_TOOLS=Join-Path $repo 'development\gh2-validation\scratch\visible-preview-perf-tools-20261201'
 $env:NUCLEI_GH2_TEST_PLUGIN=$plugin
 $env:NUCLEI_SAMPLER_GHIO_ROOT=$run
 $env:NUCLEI_STAGED_YAK_STARTER_SCRIPT=Join-Path $PSScriptRoot 'staged_yak_starter_probe.py'
 [IO.File]::WriteAllText((Join-Path $profile 'roaming\Settings\CustomPluginInclude.txt'),$plugin+[Environment]::NewLine,[Text.UTF8Encoding]::new($false))
 $script=Join-Path $PSScriptRoot 'staged_yak_isolated_poststart.py'
 $macro='-_RunPythonScript '+$script+' _Enter'
 $process=Start-Process -FilePath $RhinoExe -ArgumentList @('/scheme=NucleiGh2StagedYakIsolated','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
 $summary.pid=$process.Id
 if(-not $process.WaitForExit($TimeoutSeconds*1000)){Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue; $summary.reason='Owned Rhino timed out'}
 elseif(Test-Path (Join-Path $run 'staged-yak-starter-result.json')) {
  $summary.result=Get-Content (Join-Path $run 'staged-yak-starter-result.json') -Raw | ConvertFrom-Json
  if($summary.result.status -eq 'pass_sample'){$summary.status='pass_sample'} else {$summary.reason='Staged starter check blocked'}
 } else {$summary.reason='Starter result missing; inspect isolated poststart and dispatch evidence'}
 foreach($item in $expected.GetEnumerator()) {
  if((Get-FileHash -LiteralPath (Join-Path $ExtractedPackage $item.Key) -Algorithm SHA256).Hash -ne $item.Value){$summary.status='blocked';$summary.reason='Extracted package source changed'}
 }
} catch {$summary.reason=$_.Exception.ToString()}
finally {
 [IO.File]::WriteAllText((Join-Path $run 'summary.json'),(ConvertTo-Json $summary -Depth 10),[Text.UTF8Encoding]::new($false))
 Write-Output "Summary: $(Join-Path $run 'summary.json')"
 Write-Output "Replay: $($summary.replay)"
}
if($summary.status -ne 'pass_sample'){exit 2}
