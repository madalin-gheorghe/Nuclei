param()
$ErrorActionPreference='Stop'
if(@(Get-Process Rhino -ErrorAction SilentlyContinue).Count){throw 'Save and close Rhino before replacing the adapter.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$path=Join-Path $repo 'development\gh2-validation\scratch\preview-layers-20261203\deployment.json'
$m=Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
if($m.status -eq 'applied'){Write-Output 'Preview fix is already installed.';exit 0}
$expected=Join-Path $env:LOCALAPPDATA 'Nuclei\Grasshopper2\Nuclei4.GH2.rhp'
if([IO.Path]::GetFullPath($m.target) -ne [IO.Path]::GetFullPath($expected)){throw 'Unexpected adapter target'}
foreach($check in @(@{path=$m.target;hash=$m.before},@{path=$m.backup;hash=$m.before},@{path=$m.source;hash=$m.after})){
 if((Get-FileHash -LiteralPath $check.path).Hash -ne $check.hash){throw "Deployment file changed: $($check.path)"}
}
try{
 Copy-Item -LiteralPath $m.source -Destination $m.target -Force
 if((Get-FileHash -LiteralPath $m.target).Hash -ne $m.after){throw 'Installed adapter hash differs'}
}catch{
 Copy-Item -LiteralPath $m.backup -Destination $m.target -Force
 throw
}
$m.status='applied';$m | ConvertTo-Json | Set-Content -LiteralPath $path -Encoding utf8
Write-Output 'Installed and hash-verified the preview adapter. Shared runtime and definition files were not changed.'
