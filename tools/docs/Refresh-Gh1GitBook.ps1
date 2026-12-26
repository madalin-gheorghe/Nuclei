[CmdletBinding()]
param(
 [string]$OutputDirectory = (Join-Path (Resolve-Path "$PSScriptRoot\..\..").Path ('development\gh1-gitbook\scratch\gh1-gitbook-refresh-' + (Get-Date -Format 'yyyy-MM-dd'))),
 [switch]$SkipCapture,
 [int]$CaptureTimeoutSeconds = 1200
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
& "$PSScriptRoot\Stage-Gh1GitBookRefresh.ps1" -OutputDirectory $out | Out-Null
if (!$SkipCapture) {
 & "$PSScriptRoot\..\DefinitionLayout\Capture-Gh1Batch.ps1" -StagingDirectory $out -TimeoutSeconds $CaptureTimeoutSeconds | Out-Null
 if ($LASTEXITCODE -ne 0) { throw 'Native GH1 capture failed' }
}
$python = (Get-Command python -ErrorAction Stop).Source
& $python "$PSScriptRoot\build_json_references.py" (Join-Path $out 'xml') --mapping (Join-Path $out 'manifest.json') --output $out --examples-only | Set-Content (Join-Path $out 'json-build-stats.json') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw 'GH_IO JSON build failed' }
& $python "$PSScriptRoot\finalize_gh1_examples.py" $out | Set-Content (Join-Path $out 'finalize-summary.json') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw 'Example page generation failed' }
& $python "$PSScriptRoot\verify_gh1_examples.py" $out | Set-Content (Join-Path $out 'verification-summary.json') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw 'Example verification failed' }
$summary = Get-Content (Join-Path $out 'verification-summary.json') -Raw | ConvertFrom-Json
if ($summary.passed -ne 18) { throw "Only $($summary.passed)/18 examples passed: $out" }
Write-Output "Verified 18/18 examples: $out"
