param([switch]$Apply)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$evidence=Join-Path $repo 'development\gh2-validation\scratch\process-error-20261203'
$stage=Join-Path $evidence 'runtime-4.2'
$backup=Join-Path $evidence 'installed-before'
$source=Join-Path $env:LOCALAPPDATA 'Nuclei\Grasshopper2'
$library=Join-Path $env:APPDATA 'Grasshopper\Libraries'
$legacy=Join-Path $library 'Nuclei4'
$manifestPath=Join-Path $evidence 'repair-manifest.json'
$shared=@('Nuclei4.Core.dll','Nuclei4.Display.Abstractions.dll','Nuclei4.Display.D3D11.dll','Nuclei4.Gpu.Abstractions.dll','Nuclei4.Gpu.D3D11.dll')
if(!$Apply){
 if(Test-Path -LiteralPath $manifestPath){throw 'Preparation already exists; preserve the first backup and use -Apply.'}
 New-Item -ItemType Directory -Force $stage,$backup | Out-Null
 foreach($name in ($shared+@('Nuclei4.dll','Nuclei4.deps.json'))){
  $path=Join-Path $source $name
  if($name -eq 'Nuclei4.deps.json' -and !(Test-Path -LiteralPath $path)){
   $path=Join-Path $repo 'src\v4\Nuclei4\bin\Release\net7.0-windows\Nuclei4.deps.json'
   $deps=Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
   if(!($deps.libraries.PSObject.Properties.Name -contains 'Nuclei4/4.2.0')){throw 'Dependency manifest is not for 4.2.0'}
  }
  if(!(Test-Path -LiteralPath $path)){throw "Missing consistent installed source: $path"}
  if($name.EndsWith('.dll') -and [Reflection.AssemblyName]::GetAssemblyName($path).Version.ToString() -ne '4.2.0.0'){throw "Unexpected source version: $path"}
  Copy-Item -LiteralPath $path -Destination (Join-Path $stage $name)
 }
 Copy-Item -LiteralPath (Join-Path $stage 'Nuclei4.dll') -Destination (Join-Path $stage 'Nuclei4.gha')
 $rows=@()
 foreach($location in @(@{name='libraries-root';path=$library},@{name='nuclei4-folder';path=$legacy})){
  $names=$shared+@('Nuclei4.deps.json')
  if($location.name -eq 'nuclei4-folder'){$names+=@('Nuclei4.gha')}
  foreach($name in $names){
   $target=Join-Path $location.path $name
   if(!(Test-Path -LiteralPath $target)){throw "Expected existing Nuclei target is absent: $target"}
   $oldHash=(Get-FileHash -LiteralPath $target).Hash
   $newFile=Join-Path $stage $name;$newHash=(Get-FileHash -LiteralPath $newFile).Hash
   $folder=Join-Path $backup $location.name;New-Item -ItemType Directory -Force $folder | Out-Null
   $saved=Join-Path $folder $name;Copy-Item -LiteralPath $target -Destination $saved
   if((Get-FileHash -LiteralPath $saved).Hash -ne $oldHash){throw 'Backup mismatch'}
   $rows+=@{target=$target;backup=$saved;source=$newFile;old_hash=$oldHash;new_hash=$newHash}
  }
 }
 @{status='prepared';reason='Align old GH1 shared-runtime copies and model with the already-installed GH2 4.2 model; prevent mixed 4.1/4.2 assembly binding';files=$rows} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding utf8
 Write-Output "Prepared $($rows.Count) precisely scoped Nuclei replacements; originals backed up. No installed files changed."
 exit 0
}
if(@(Get-Process Rhino -ErrorAction SilentlyContinue).Count){throw 'Save and close Rhino first; loaded assemblies cannot be replaced safely.'}
$manifest=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if($manifest.status -eq 'applied'){Write-Output 'Repair already applied.';exit 0}
foreach($row in $manifest.files){
 if((Get-FileHash -LiteralPath $row.target).Hash -ne $row.old_hash){throw "Target changed since preparation: $($row.target)"}
 if((Get-FileHash -LiteralPath $row.source).Hash -ne $row.new_hash){throw "Staged source changed: $($row.source)"}
 if((Get-FileHash -LiteralPath $row.backup).Hash -ne $row.old_hash){throw "Backup changed: $($row.backup)"}
}
$changed=@()
try{
 foreach($row in $manifest.files){
  $changed+=@($row)
  Copy-Item -LiteralPath $row.source -Destination $row.target -Force
  if((Get-FileHash -LiteralPath $row.target).Hash -ne $row.new_hash){throw "Installed hash mismatch: $($row.target)"}
 }
}catch{
 foreach($row in $changed){Copy-Item -LiteralPath $row.backup -Destination $row.target -Force}
 throw
}
$manifest.status='applied';$manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding utf8
Write-Output "Applied and hash-verified $($manifest.files.Count) Nuclei replacements. No definition files changed."
