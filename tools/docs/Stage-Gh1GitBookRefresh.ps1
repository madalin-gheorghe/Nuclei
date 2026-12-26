[CmdletBinding()]
param([string]$OutputDirectory = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh1-gitbook\scratch\gh1-gitbook-refresh-2026-12-11'))))
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$source = Join-Path $repo 'examples\v4'
$pages = Join-Path $repo 'docs\user-guide\examples'
$out = [IO.Path]::GetFullPath($OutputDirectory)
$files = Join-Path $out 'files'
$xml = Join-Path $out 'xml'
New-Item -ItemType Directory -Force $files,$xml | Out-Null
$map = [ordered]@{
 '01_Slime Intro'='01-slime-intro'; '02_Minimizing Transport Networks Simple'='03-minimizing-transport-networks-1';
 '03_Minimizing Transport Networks Complex'='04-minimizing-transport-networks-2'; '04_Growth 1'='11-growth-1';
 '05_Growth 2'='12-growth-2'; '06_Multiple Populations'='10-multiple-populations';
 '07_Gradient Map'='02-gradient-map'; '08_City Map'='05-city-map';
 '09_City Map + Multiple Populations'='05-city-map2'; '10_Attractor Curves 1'='06-attractor-curves-1';
 '11_Attractor Curves 2'='07-attractor-curves-2'; '12_Vector Fields 1'='08-vector-fields-1';
 '13_Vector Fields 2'='09-vector-fields-2'; '14_3D Intro'='15-3d-intro';
 '15_Function Voxels'='16-function-voxels'; '16_Ants Intro'='13-ants-intro';
 '17_Ants Complex'='14-ants-complex'; '18_Ants 3D Intro'='13-ants-intro-3d'
}
if ((Get-ChildItem $source -File -Filter '*.gh').Count -ne 18 -or $map.Count -ne 18 -or @($map.Values | Select-Object -Unique).Count -ne 18) { throw 'Expected exactly 18 unique source/page pairs.' }
$plugin = Join-Path $env:APPDATA 'McNeel\Rhinoceros\packages\9.0\Nuclei4\4.2.2\net7.0-windows\Nuclei4.gha'
if (!(Test-Path -LiteralPath $plugin -PathType Leaf)) {
    $plugin = Join-Path $env:APPDATA 'Grasshopper\Libraries\Nuclei4.gha'
}
if (!(Test-Path $plugin)) { throw "Current GH1 build missing: $plugin" }
$pluginHash = (Get-FileHash $plugin -Algorithm SHA256).Hash.ToLowerInvariant()
$rows = @()
foreach ($key in $map.Keys) {
 $slug = $map[$key]
 $gh = Join-Path $source ($key + '.gh')
 $page = Join-Path $pages ($slug + '.md')
 if (!(Test-Path $gh) -or !(Test-Path $page)) { throw "Missing source or page: $key => $slug" }
 $dest = Join-Path $files ($slug + '.gh')
 Copy-Item -LiteralPath $gh -Destination $dest -Force
 $hash = (Get-FileHash $gh -Algorithm SHA256).Hash.ToLowerInvariant()
 if ((Get-FileHash $dest -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash) { throw "Copy mismatch: $key" }
 $assets = @(Get-ChildItem $source -File | Where-Object BaseName -eq $key | Where-Object Extension -ne '.gh' | ForEach-Object {
  [ordered]@{name=$_.Name;sha256=(Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}
 })
 $rows += [ordered]@{source=($key+'.gh');page=($slug+'.md');slug=$slug;sha256=$hash;assets=$assets;pluginSha256=$pluginHash;captureStatus='not-run';verificationStatus='not-verified'}
}
$rows | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $out 'manifest.json') -Encoding utf8
$ghIo = 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper\GH_IO.dll'
if (!(Test-Path $ghIo)) { throw "GH_IO missing: $ghIo" }
& dotnet run --project (Join-Path $PSScriptRoot 'DefinitionArchiveExporter') -- $ghIo $files $xml
if ($LASTEXITCODE -ne 0) { throw 'GH_IO export failed' }
$captureReport = Join-Path $out 'capture-report.json'
$captured = @{}
if (Test-Path $captureReport) {
 foreach ($captureRow in @(Get-Content $captureReport -Raw | ConvertFrom-Json)) {
  $loaded = @($captureRow.loadedNucleiAssemblies | Where-Object name -eq 'Nuclei4')
  if ($captureRow.status -eq 'pass' -and $loaded.Count -eq 1 -and
      [IO.Path]::GetFullPath($loaded[0].path).Equals([IO.Path]::GetFullPath($plugin),[StringComparison]::OrdinalIgnoreCase) -and
      $captureRow.source.StartsWith(($source + [IO.Path]::DirectorySeparatorChar),[StringComparison]::OrdinalIgnoreCase)) {
   $sourceCanvas = Join-Path (Join-Path $out 'canvas-by-source') ([IO.Path]::ChangeExtension([IO.Path]::GetFileName($captureRow.source),'.png'))
   if (Test-Path $sourceCanvas) { $captured[[IO.Path]::GetFileName($captureRow.source)] = $sourceCanvas }
  }
 }
}
$cards = foreach ($row in $rows) {
 $slug = $row.slug
 $main = if ($captured.ContainsKey($row.source)) {
  $sourceCanvasName = [IO.Path]::ChangeExtension($row.source,'.png')
  $canvasUrl = 'canvas-by-source/' + [Uri]::EscapeDataString($sourceCanvasName)
  "<a href='$canvasUrl'><img src='$canvasUrl' alt='GH1 canvas from $($row.source)'></a><p>Canvas captured from this source file. Click for full resolution.</p>"
 } else { "<p class='pending'>New canvas: unavailable.</p>" }
 "<article><h2>$($row.source)</h2><p>Existing GitBook page: <code>$($row.page)</code><br>Source SHA-256: <code>$($row.sha256)</code></p>$main<p><a href='files/$slug.gh'>Staged GH download</a> · <a href='xml/$slug.xml'>GH_IO XML</a></p></article>"
}
$html = '<!doctype html><meta charset="utf-8"><title>GH1 GitBook local staging</title><style>body{font:16px system-ui;background:#f5f4f0;color:#222;max-width:1500px;margin:40px auto;padding:0 20px}article{background:white;padding:18px;border:1px solid #ccc}img{width:100%;height:auto}h2{font-size:18px}.pending{padding:18px;background:#fff0d6;color:#633f00}code{font-size:11px;overflow-wrap:anywhere}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(400px,1fr));gap:20px}</style><h1>GH1 GitBook local staging</h1><p>Captures from the 18 top-level files in C:\Nuclei\examples\v4 with the registered Nuclei 4.2.2 GH1 plugin (SHA-256: ' + $pluginHash + '). Open each image for full resolution.</p><main>' + ($cards -join "`n") + '</main>'
[IO.File]::WriteAllText((Join-Path $out 'index.html'),$html)
[IO.File]::WriteAllText((Join-Path $out ('index-current-' + $pluginHash.Substring(0,8) + '.html')),$html)
[IO.File]::WriteAllText((Join-Path $out 'index-source-order.html'),$html)
Write-Output "Staged 18 definitions and XML exports at $out"
