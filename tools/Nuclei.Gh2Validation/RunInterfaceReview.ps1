param([string]$Mode='pilot', [int]$TimeoutSeconds=180, [switch]$LeaveOpen, [string]$PluginDirectory='', [switch]$Gh2Only)
$ErrorActionPreference='Stop'
$existingRhino=@(Get-Process Rhino -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run=Join-Path $repo ('.codex-temp-gh2-reference\interface-'+$Mode+'-'+[guid]::NewGuid().ToString('N'))
if ($Mode -in 'definitionlayout','layoutcapture','missingconversion') {
    $run=Join-Path $repo ('.local-work/gh2-validation/interface-'+$Mode+'-'+[guid]::NewGuid().ToString('N'))
}
$profile=Join-Path $run 'profile'; $gh1=Join-Path $run 'gh1'; $gh2=Join-Path $run 'gh2'
New-Item -ItemType Directory -Force "$profile\roaming\Settings","$gh1\Libraries",$gh2,"$run\tools" | Out-Null
$source=Join-Path $repo 'src\v4\Nuclei4.GH2\bin\Release\net8.0-windows'
if($PluginDirectory){$gh2=(Resolve-Path -LiteralPath $PluginDirectory).Path;if($Mode -notin 'missingconversion','definitionlayout','layoutcapture' -or (Test-Path -LiteralPath "$gh2\Nuclei4.dll")){$source=$gh2}}
else{Get-ChildItem $source -File | Where-Object Extension -in '.dll','.rhp','.json','.gha','.config' | Copy-Item -Destination $gh2}
Get-ChildItem $source -File | Where-Object { $_.Extension -in '.dll','.gha','.json','.config' -and $_.Name -match '^(Nuclei4|Vortice\.|SharpGen\.)' } | Copy-Item -Destination "$gh1\Libraries"
if(!(Test-Path -LiteralPath "$gh1\Libraries\Nuclei4.gha")){
 Copy-Item -LiteralPath "$gh1\Libraries\Nuclei4.dll" -Destination "$gh1\Libraries\Nuclei4.gha"
}
Copy-Item "$PSScriptRoot\gh1_prepare.py","$PSScriptRoot\isolated_archive_profile_preflight.py" -Destination "$run\tools"
$bootstrap=Get-Content "$PSScriptRoot\isolated_archive_bootstrap.py" -Raw
$start=$bootstrap.IndexOf("  for name in ('gh1_registry.py'")
$end=$bootstrap.IndexOf(' except Exception:', $start)
if($start -lt 0 -or $end -lt 0){throw 'Bootstrap boundary changed'}
$bootstrap=$bootstrap.Substring(0,$start)+"  path=os.path.join(os.environ['NUCLEI_INTERFACE_TOOLS'],'gh2_interface_probe.py')`n  exec(compile(open(path).read(),path,'exec'),{})`n"+$bootstrap.Substring($end)
if ($Mode -eq 'definitionlayout') {
 $bootstrap=$bootstrap.Replace("'gh2_interface_probe.py'","'../DefinitionLayout/host.py'")
}
if ($Mode -eq 'layoutcapture') {
 $bootstrap=$bootstrap.Replace("'gh2_interface_probe.py'","'../DefinitionLayout/capture.py'")
}
if ($Mode -eq 'missingconversion') {
 $bootstrap=$bootstrap.Replace("'gh2_interface_probe.py'","'../DefinitionLayout/convert_missing.py'")
}
if ($Mode -in 'missingconversion','definitionlayout','layoutcapture') {
 # Standalone Yak loads the inner adapter from bytes. Check its owning host
 # against the explicitly selected RHP when the adapter has no file location.
 $bootstrap=$bootstrap.Replace(" if len(result['candidate_assemblies'])!=1 or os.path.normcase(os.path.abspath(result['candidate_assemblies'][0]['path']))!=os.path.normcase(expected):raise Exception('staged GH2 candidate not uniquely loaded')", @'
 adapters=[a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='Nuclei4.GH2']
 hosts=[a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name=='Nuclei4.GH2.Host']
 loaded=False
 if len(adapters)==1:
  if adapters[0].Location:
   loaded=os.path.normcase(os.path.abspath(adapters[0].Location))==os.path.normcase(expected)
  elif len(hosts)==1 and hosts[0].Location:
   loaded=(os.path.normcase(os.path.abspath(hosts[0].Location))==os.path.normcase(expected)
           and adapters[0].GetName().Version==hosts[0].GetName().Version)
 if not loaded:raise Exception('Selected GH2 adapter or standalone host was not uniquely loaded')
'@)
}
if($Gh2Only){
 $bootstrap=$bootstrap.Replace("  if not Rhino.RhinoApp.RunScript('_Grasshopper',False):raise Exception('GH1 command failed')",'  pass # Deliberately do not start GH1 or preload GPU dependencies.')
 $bootstrap=$bootstrap.Replace("'gh2_interface_probe.py'","'gh2_cold_gpu_check.py'")
}
if($LeaveOpen){$bootstrap=$bootstrap.Replace(" Rhino.RhinoApp.RunScript('_-Exit _Enter',False)"," pass # Leave task-owned editor open for visual inspection.")}
if($Mode -in 'normal','savedrun','processerror01','processerror02','processerror03','previewlayer2d','previewlayer3d' -or $Gh2Only){$bootstrap=$bootstrap.Replace(" Rhino.RhinoApp.RunScript('_-Exit _Enter',False)"," pass # Deferred native Idle verification closes this owned host.")}
[IO.File]::WriteAllText("$run\tools\bootstrap.py",$bootstrap)
$env:NUCLEI_GH2_TEST_PROFILE=$profile;$env:NUCLEI_GH2_TEST_TOOLS="$run\tools";$env:NUCLEI_GH2_TEST_PLUGIN="$gh2\Nuclei4.GH2.rhp"
$env:NUCLEI_GH1_PRIVATE_ROOT=$gh1;$env:NUCLEI_INTERFACE_TOOLS=$PSScriptRoot;$env:NUCLEI_INTERFACE_MODE=$Mode;$env:NUCLEI_INTERFACE_ROOT=$run
$env:NUCLEI_INTERFACE_LEAVE_OPEN=if($LeaveOpen){'1'}else{'0'}
[IO.File]::WriteAllText("$profile\roaming\Settings\CustomPluginInclude.txt",$env:NUCLEI_GH2_TEST_PLUGIN+[Environment]::NewLine)
$candidateFiles=@("$gh2\Nuclei4.GH2.rhp")
if (Test-Path -LiteralPath "$gh2\Nuclei4.dll") {
    $candidateFiles+=@("$gh2\Nuclei4.dll","$gh2\Nuclei4.Gpu.D3D11.dll")
}
Get-FileHash -LiteralPath $candidateFiles | Select-Object Path,Hash | ConvertTo-Json | Set-Content "$run\candidate.json"
$macro='-_RunPythonScript '+"$run\tools\bootstrap.py"+' _Enter'
$windowStyle=if($LeaveOpen){'Normal'}else{'Hidden'}
$process=Start-Process 'C:\Program Files\Rhino 9\System\Rhino.exe' -ArgumentList @('/scheme=NucleiInterfaces','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle $windowStyle -PassThru
@{run=$run;pid=$process.Id;mode=$Mode;preserved_existing_pids=$existingRhino} | ConvertTo-Json | Set-Content "$run\launch.json"
Write-Output "Run: $run; PID: $($process.Id)"
$deadline=[DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
while(-not $process.WaitForExit(500)) {
 if(Test-Path "$run\result.json") { if($LeaveOpen){Write-Output 'Ready for inspection';exit 0} }
 if([DateTime]::UtcNow -gt $deadline){Stop-Process -Id $process.Id;throw "Owned probe timed out: $run"}
}
if(Test-Path "$run\result.json"){
 $capture=Get-Content "$run\result.json" -Raw | ConvertFrom-Json
 @{status=$capture.status;run=$run;reason=$capture.reason} | ConvertTo-Json
 if($capture.status -ne 'pass' -and $Mode -ne 'missingconversion'){exit 2}
}else{throw "Result missing: $run"}
