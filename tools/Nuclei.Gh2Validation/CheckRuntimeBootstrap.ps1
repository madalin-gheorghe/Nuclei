param([ValidateSet('clean','oldfirst','newfirst','mixedbundle','missingbundle','missinggpu','mixedgpu')][string]$Case='clean', [string]$CandidateDirectory='', [string]$ResultDirectory='')
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$root=Join-Path $repo 'development\gh2-validation\scratch\process-error-20261203'
$candidate=Join-Path $root 'bootstrap-candidate'
$old=Join-Path $root 'installed-before\libraries-root\Nuclei4.Gpu.Abstractions.dll'
if($CandidateDirectory){$candidate=[IO.Path]::GetFullPath($CandidateDirectory)}
if($ResultDirectory){$root=[IO.Path]::GetFullPath($ResultDirectory);New-Item -ItemType Directory -Force $root | Out-Null}
$context=[Runtime.Loader.AssemblyLoadContext]::Default
$result=@{case=$Case;status='failed'}
try{
 if($Case -in 'mixedbundle','missingbundle','missinggpu','mixedgpu'){
  $copy=Join-Path $root ('bootstrap-'+$Case);New-Item -ItemType Directory -Force $copy | Out-Null
  $excluded=if($Case -in 'missinggpu','mixedgpu'){'Vortice.Direct3D11.dll'}else{'Nuclei4.Gpu.Abstractions.dll'}
  Get-ChildItem -LiteralPath $candidate -File | Where-Object Name -ne $excluded | Copy-Item -Destination $copy
  if($Case -in 'missinggpu','mixedgpu'){Copy-Item (Join-Path $candidate 'Nuclei4.Gpu.Abstractions.dll') $copy -Force}
  if($Case -eq 'mixedbundle'){Copy-Item -LiteralPath $old -Destination (Join-Path $copy 'Nuclei4.Gpu.Abstractions.dll')}
  if($Case -eq 'mixedgpu'){Copy-Item -LiteralPath (Join-Path $candidate 'Vortice.Mathematics.dll') -Destination (Join-Path $copy 'Vortice.Direct3D11.dll')}
  $candidate=$copy
 }
 if($Case -eq 'oldfirst'){$null=$context.LoadFromAssemblyPath($old)}
 $a=$context.LoadFromAssemblyPath((Join-Path $candidate 'Nuclei4.GH2.rhp'))
 [Runtime.CompilerServices.RuntimeHelpers]::RunModuleConstructor($a.ManifestModule.ModuleHandle)
 if($Case -in 'oldfirst','mixedbundle','missingbundle','missinggpu','mixedgpu'){throw 'Expected bootstrap rejection was absent'}
 if($Case -eq 'newfirst'){
  try{$null=$context.LoadFromAssemblyPath($old)}catch{ $result.old_copy_rejected=$true }
 }
 $loaded=@($context.Assemblies | Where-Object {$_.GetName().Name -like 'Nuclei4*'} | ForEach-Object {@{name=$_.GetName().Name;version=$_.GetName().Version.ToString();path=$_.Location}})
 if(@($loaded | Where-Object version -ne '4.2.0.0').Count){throw 'Mixed version escaped bootstrap'}
 if(@($loaded | Where-Object name -eq 'Nuclei4.Gpu.Abstractions').Count -ne 1){throw 'Missing pinned GPU contracts'}
 $result.assemblies=$loaded;$result.status='pass'
}catch{
 $message=$_.Exception.ToString();$result.message=$message
 $expected=($Case -eq 'oldfirst' -and $message.Contains('older shared library already loaded')) -or ($Case -in 'mixedbundle','mixedgpu' -and $message.Contains('installation contains mixed versions')) -or ($Case -in 'missingbundle','missinggpu' -and $message.Contains('installation is incomplete'))
 if($expected){$result.status='pass';$result.rejected_with_actionable_installation_error=$true}
}
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $root ('bootstrap-'+$Case+'-result.json')) -Encoding utf8
$result | ConvertTo-Json -Depth 7
if($result.status -ne 'pass'){exit 2}
