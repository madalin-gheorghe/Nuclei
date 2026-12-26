param()
$ErrorActionPreference='Stop'
if(@(Get-Process Rhino -ErrorAction SilentlyContinue).Count){throw 'Save and close Rhino before replacing the adapter.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$root=Join-Path $repo 'development\gh2-validation\scratch\pan-stutter-20261203'
$source=Join-Path $root 'timer-final\Nuclei4.GH2.rhp'
$installed=Join-Path $env:LOCALAPPDATA 'Nuclei\Grasshopper2'
$target=Join-Path $installed 'Nuclei4.GH2.rhp'
$before='56051551C9BF04E46A50EAB68014586733F1833AAD86D133F3DC11D248C490A2'
$after='7E8B5AF1D87B3DFDF1392FFA9FBD6CB6434DF13101EF275D5FA11CF1B2F54F1D'
if((Get-FileHash $target).Hash -eq $after){Write-Output 'Scheduling fix already installed.';exit 0}
if((Get-FileHash $target).Hash -ne $before -or (Get-FileHash $source).Hash -ne $after){throw 'Installed adapter or tested candidate changed'}
$unchanged=@{}
Get-ChildItem $installed -File | Where-Object Name -ne 'Nuclei4.GH2.rhp' | ForEach-Object {
 $hash=(Get-FileHash $_.FullName).Hash
 if($hash -ne (Get-FileHash (Join-Path (Split-Path $source) $_.Name)).Hash){throw "Dependency changed: $($_.Name)"}
 $unchanged[$_.Name]=$hash
}
$backup=Join-Path $root 'installed-before.rhp'
Copy-Item $target $backup
if((Get-FileHash $backup).Hash -ne $before){throw 'Backup mismatch'}
try{
 Copy-Item $source $target -Force
 if((Get-FileHash $target).Hash -ne $after){throw 'Installed adapter hash mismatch'}
}catch{Copy-Item $backup $target -Force;throw}
@{status='applied';target=$target;source=$source;backup=$backup;before=$before;after=$after;other_files=$unchanged} | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $root 'deployment.json')
Write-Output 'Installed scheduling fix; backup and unchanged dependencies verified.'
