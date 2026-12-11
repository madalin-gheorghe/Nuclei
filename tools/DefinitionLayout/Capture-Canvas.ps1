[CmdletBinding()]
param([Parameter(Mandatory)][string]$Path,[Parameter(Mandatory)][string]$OutputDirectory,
      [int]$ExpectedSliderCount=14,[string[]]$FocusLabels=@('Diffuse Rate','Decay Rate','Falloff','Diffuse Range'),
      [int]$TimeoutSeconds=180)
$ErrorActionPreference='Stop'
$file=(Get-Item -LiteralPath $Path).FullName
$out=[IO.Directory]::CreateDirectory($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)).FullName
$request=Join-Path $out 'capture-request.json'
@{source=$file;overview=(Join-Path $out 'canvas.png');focus=(Join-Path $out 'sliders.png');
  report=(Join-Path $out 'capture.json');expected_slider_count=$ExpectedSliderCount;focus_labels=$FocusLabels} |
  ConvertTo-Json -Depth 3 | Set-Content -LiteralPath $request -Encoding utf8
$prior=$env:NUCLEI_CAPTURE_REQUEST
try {
    $env:NUCLEI_CAPTURE_REQUEST=$request
    & "$PSScriptRoot/../Nuclei.Gh2Validation/RunInterfaceReview.ps1" -Mode layoutcapture -TimeoutSeconds $TimeoutSeconds -PluginDirectory "$env:LOCALAPPDATA/Nuclei/Grasshopper2"
} finally { $env:NUCLEI_CAPTURE_REQUEST=$prior }
if (!(Test-Path -LiteralPath (Join-Path $out 'capture.json'))) { throw 'Native canvas capture failed.' }
Get-Content -LiteralPath (Join-Path $out 'capture.json') -Raw
