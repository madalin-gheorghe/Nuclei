[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Path,
    [Parameter(Mandatory)][string]$OutputPath,
    [string]$PluginDirectory
)
$ErrorActionPreference = 'Stop'
$source = Get-Item -LiteralPath $Path
if ($source.PSIsContainer -or $source.Extension -ne '.gh') {
    throw 'Choose a saved GH1 .gh definition.'
}
$destination = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if ([IO.Path]::GetExtension($destination) -ne '.ghz' -or
    (Test-Path -LiteralPath $destination) -or
    !(Test-Path -LiteralPath (Split-Path -Parent $destination) -PathType Container)) {
    throw 'Choose a new .ghz output path in an existing folder.'
}
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
$stage = Join-Path $repo ('development/gh2-validation/scratch/conversion-' + [guid]::NewGuid().ToString('N'))
$inputFolder = Join-Path $stage 'GH1'
$outputFolder = Join-Path $stage 'GH2'
[void][IO.Directory]::CreateDirectory($inputFolder)
[void][IO.Directory]::CreateDirectory($outputFolder)
Copy-Item -LiteralPath $source.FullName -Destination $inputFolder
$previous = $env:NUCLEI_MISSING_CONVERSION_STAGE
try {
    $env:NUCLEI_MISSING_CONVERSION_STAGE = $stage
    $run = & "$PSScriptRoot/../Nuclei.Gh2Validation/RunInterfaceReview.ps1" -Mode missingconversion -PluginDirectory $PluginDirectory -TimeoutSeconds 360
    $launch = ($run | Select-Object -Skip 1) -join "`n" | ConvertFrom-Json
    $reportPath = Join-Path $launch.run 'result.json'
    $report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
    $candidate = Join-Path $outputFolder ($source.BaseName + '.converted.ghz')
    if ($report.status -ne 'pass' -or $report.files.placeholders.Count -or
        !(Test-Path -LiteralPath $candidate -PathType Leaf)) {
        throw "Conversion needs review. See $reportPath"
    }
    [IO.File]::Copy($candidate, $destination, $false)
    Write-Output $destination
} finally {
    $env:NUCLEI_MISSING_CONVERSION_STAGE = $previous
}
