param()
$ErrorActionPreference='Stop'
if(@(Get-Process Rhino -ErrorAction SilentlyContinue).Count){throw 'Save and close Rhino before replacing the adapter.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$root=Join-Path $repo 'development\gh2-validation\scratch\trail-cadence-20261203'
$source=Join-Path $repo 'src\v4\Nuclei4.GH2\bin\Release\net8.0-windows\Nuclei4.GH2.rhp'
$installed=Join-Path $env:LOCALAPPDATA 'Nuclei\Grasshopper2'
$target=Join-Path $installed 'Nuclei4.GH2.rhp'
$before='7E8B5AF1D87B3DFDF1392FFA9FBD6CB6434DF13101EF275D5FA11CF1B2F54F1D'
$after='578D06C234B7309211E1AE43B85340ECAF7083D31D83A00BB5023D740F4EA220'
if((Get-FileHash $target).Hash -eq $after){Write-Output 'Trail colour and cadence fix already installed.';exit 0}
if((Get-FileHash $target).Hash -ne $before -or (Get-FileHash $source).Hash -ne $after){throw 'Installed adapter or tested candidate changed'}
$checks='interface-panlifecycle-298210bc7a954cf5be505e4070ead1ca','interface-panprobe06-da93e46e4efd411ea7bd500f75c4dfa6','interface-trailcolors06-ea74944e9a904cb3bfe9d957e9cbb05e'
foreach($check in $checks){
 $run=Join-Path $repo "development\gh2-validation\scratch\$check"
 if((Get-Content "$run\result.json" -Raw|ConvertFrom-Json).status -ne 'pass'){throw "Native verification failed: $check"}
 if((Get-FileHash "$run\gh2\Nuclei4.GH2.rhp").Hash -ne $after){throw "Verification used another adapter: $check"}
}
$unchanged=@{}
Get-ChildItem $installed -File | Where-Object Name -ne 'Nuclei4.GH2.rhp' | ForEach-Object {$unchanged[$_.Name]=(Get-FileHash $_.FullName).Hash}
$backup=Join-Path $root 'installed-before.rhp'
Copy-Item $target $backup
if((Get-FileHash $backup).Hash -ne $before){throw 'Backup mismatch'}
try{
 Copy-Item $source $target -Force
 if((Get-FileHash $target).Hash -ne $after){throw 'Installed adapter hash mismatch'}
 foreach($name in $unchanged.Keys){if((Get-FileHash (Join-Path $installed $name)).Hash -ne $unchanged[$name]){throw "Installed dependency changed: $name"}}
}catch{Copy-Item $backup $target -Force;throw}
@{status='applied';target=$target;source=$source;backup=$backup;before=$before;after=$after;other_files=$unchanged} | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $root 'deployment.json')
Write-Output 'Installed verified trail colour and 30-update cadence repair; backup and unchanged dependencies verified.'
