[CmdletBinding()]
param(
 [string]$StagingDirectory = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh1-gitbook\scratch\gh1-gitbook-refresh-2026-12-11'))),
 [switch]$Pilot,
 [int]$TimeoutSeconds = 1200
)
$ErrorActionPreference = 'Stop'
$stage = (Resolve-Path $StagingDirectory).Path
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
$sourceDirectory = Join-Path $repo 'examples\v4'
$plugin = Join-Path $env:APPDATA 'McNeel\Rhinoceros\packages\9.0\Nuclei4\4.2.2\net7.0-windows\Nuclei4.gha'
if (!(Test-Path -LiteralPath $plugin -PathType Leaf)) {
    $plugin = Join-Path $env:APPDATA 'Grasshopper\Libraries\Nuclei4.gha'
}
if (!(Test-Path $plugin)) { throw "Installed GH1 plugin missing: $plugin" }
$pluginHash = (Get-FileHash $plugin -Algorithm SHA256).Hash.ToLowerInvariant()
if ($pluginHash -ne '7c41185be759be77c01f5ef2fbc7e5e04b35fdf906ca89e10557e801f7928ecf') { throw "Unexpected installed GH1 plugin build: $pluginHash" }
$images = Join-Path $stage 'canvas-by-source'
New-Item -ItemType Directory -Force $images | Out-Null
$mapping = @(Get-Content (Join-Path $stage 'manifest.json') -Raw | ConvertFrom-Json)
if ($mapping.Count -ne 18 -or (Get-ChildItem $sourceDirectory -File -Filter '*.gh').Count -ne 18) { throw 'Expected 18 mapped top-level source definitions.' }
$entries = @($mapping | Sort-Object slug | Where-Object {
 !$Pilot -or $_.slug -in @('01-slime-intro','02-gradient-map')
} | ForEach-Object {
 $source = Join-Path $sourceDirectory $_.source
 if (!(Test-Path $source)) { throw "Missing source definition: $source" }
 $hash = (Get-FileHash $source -Algorithm SHA256).Hash.ToLowerInvariant()
 if ($hash -ne $_.sha256) { throw "Source changed since staging: $source" }
 @{ source = $source; overview = (Join-Path $images ([IO.Path]::ChangeExtension($_.source,'.png'))) }
})
if ($entries.Count -ne $(if($Pilot){2}else{18})) { throw "Unexpected definition count: $($entries.Count)" }
$request = Join-Path $stage $(if($Pilot){'capture-pilot-request.json'}else{'capture-request.json'})
$report = Join-Path $stage $(if($Pilot){'capture-pilot-report.json'}else{'capture-report.json'})
@{ entries = $entries; report = $report } | ConvertTo-Json -Depth 5 | Set-Content $request -Encoding utf8
$run = Join-Path $stage ('rhino-gh1-' + [guid]::NewGuid().ToString('N'))
$private = Join-Path $run 'gh1'
New-Item -ItemType Directory -Force (Join-Path $private 'Libraries') | Out-Null
$env:NUCLEI_CAPTURE_REQUEST = $request
$env:NUCLEI_INTERFACE_ROOT = $run
$env:NUCLEI_GH1_PRIVATE_ROOT = $private
$env:NUCLEI_EXPECTED_GH1_PLUGIN = $plugin
$bootstrap = Join-Path $PSScriptRoot 'gh1_capture_bootstrap.py'
$macro = '-_RunPythonScript ' + $bootstrap + ' _Enter'
$process = Start-Process 'C:\Program Files\Rhino 9\System\Rhino.exe' -ArgumentList @('/scheme=NucleiGh1Capture','/notemplate','/netcore',('/runscript="'+$macro+'"')) -WindowStyle Hidden -PassThru
@{pid=$process.Id;run=$run;request=$request;pluginPath=$plugin;pluginSha256=$pluginHash} | ConvertTo-Json | Set-Content (Join-Path $run 'launch.json')
$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
try {
 while (!$process.WaitForExit(500)) {
  if ([DateTime]::UtcNow -gt $deadline) { Stop-Process -Id $process.Id; throw "Rhino capture timed out: $run" }
 }
 if (!(Test-Path (Join-Path $run 'result.json'))) { throw "Rhino exited without a capture result: $run" }
 $result = Get-Content (Join-Path $run 'result.json') -Raw | ConvertFrom-Json
 if ($result.status -ne 'pass') { throw "Rhino capture failed: $($result.reason)" }
 if (!(Test-Path $report)) { throw "Capture report missing: $run" }
 Write-Output "Run: $run"
 Get-Content $report -Raw
} finally {
 Remove-Item Env:NUCLEI_CAPTURE_REQUEST,Env:NUCLEI_INTERFACE_ROOT,Env:NUCLEI_GH1_PRIVATE_ROOT,Env:NUCLEI_EXPECTED_GH1_PLUGIN -ErrorAction SilentlyContinue
}
