[CmdletBinding()]
param(
    [Parameter(Position=0)][string]$Path,
    [string]$OutputDirectory,
    [string]$Reference,
    [string]$PluginDirectory = (Join-Path $env:LOCALAPPDATA 'Nuclei\Grasshopper2')
)
$ErrorActionPreference = 'Stop'
$interactive = !$Path
if ($interactive) {
    Add-Type -AssemblyName System.Windows.Forms
    $picker = New-Object Windows.Forms.OpenFileDialog
    $picker.Title = 'Choose a Grasshopper definition to arrange'
    $picker.Filter = 'Grasshopper definitions (*.gh;*.ghx;*.ghz)|*.gh;*.ghx;*.ghz'
    if ($picker.ShowDialog() -ne 'OK') { return }
    $Path = $picker.FileName
    $picker.Dispose()
}
$elapsed = [Diagnostics.Stopwatch]::StartNew()
$source = Get-Item -LiteralPath $Path
if ($source.Extension -notin '.gh', '.ghx', '.ghz') { throw 'Choose a .gh, .ghx or .ghz definition.' }
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
if (!$Reference -and $source.Extension -eq '.ghz') {
    $candidate = Join-Path "$repo\examples\v4" ($source.BaseName + '.gh')
    if (Test-Path -LiteralPath $candidate) { $Reference = $candidate }
}
if ($Reference) {
    $refFile = Get-Item -LiteralPath $Reference
    if ($refFile.Extension -notin '.gh', '.ghx') { throw 'The visual reference must be a GH1 definition.' }
    $Reference = $refFile.FullName
}
if (!$OutputDirectory) { $OutputDirectory = Join-Path $source.DirectoryName 'Layout Reviews' }
$parent = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$suffix = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
$name = $source.BaseName + ' Review ' + $suffix
$staging = Join-Path $parent ('.preparing-' + $suffix)
$final = Join-Path $parent $name
$logRoot = Join-Path $repo 'development/gh2-validation/scratch'
$requestFolder = [IO.Directory]::CreateDirectory((Join-Path $logRoot ('layout-request-' + $suffix))).FullName
$requestFile = Join-Path $requestFolder 'request.json'
$sourceHash = (Get-FileHash -LiteralPath $source.FullName).Hash
[IO.Directory]::CreateDirectory($staging) | Out-Null
$request = @{source=$source.FullName; reference=$Reference; staging=$staging; folder=$requestFolder; tools=$PSScriptRoot}
[IO.File]::WriteAllText($requestFile, ($request | ConvertTo-Json))
$previousRequest = $env:NUCLEI_LAYOUT_REQUEST
try {
    $env:NUCLEI_LAYOUT_REQUEST = $requestFile
    # The launcher starts a separate Rhino process and configures its private profile.
    & "$PSScriptRoot\..\Nuclei.Gh2Validation\RunInterfaceReview.ps1" -Mode definitionlayout -PluginDirectory $PluginDirectory -TimeoutSeconds 360
    if (!(Test-Path -LiteralPath "$staging\review.json")) {
        $failure = Join-Path $requestFolder 'error.txt'
        if (Test-Path -LiteralPath $failure) { throw [IO.File]::ReadAllText($failure) }
        throw "Layout did not finish. Details in $requestFolder"
    }
    if ((Get-FileHash -LiteralPath $source.FullName).Hash -ne $sourceHash) { throw 'Source changed during processing. Please retry with the saved version.' }
    $report = [IO.File]::ReadAllText("$staging\review.json") | ConvertFrom-Json
    $title = [Net.WebUtility]::HtmlEncode($source.BaseName)
    $link = [Uri]::EscapeDataString($source.Name)
    $seconds = [math]::Round($elapsed.Elapsed.TotalSeconds,1)
    $notes = @($report.notes | ForEach-Object { if ($_){ '<li>' + [Net.WebUtility]::HtmlEncode($_) + '</li>' } }) -join ''
    $page = @"
<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>$title layout review</title><style>body{font:16px/1.5 system-ui,sans-serif;max-width:86rem;margin:2rem auto;padding:0 1rem;color:#242b2a}img{max-width:100%;height:auto}figure{margin:1rem 0 2rem}a{color:#006958}figcaption{font-weight:600}li{margin:.4em 0}</style>
<h1>$title</h1><p><a href="$link">Open review definition</a> &nbsp; <a href="review.json">Detailed checks and moves</a></p>
<p>Saved and reopened in $seconds seconds including Rhino startup. The copy contains $($report.final_count) canvas objects. Removed $($report.changes.removed.Count) empty conversion groups. Enabled $($report.visible_previews.Count) preview producers.</p>
<ul>$notes</ul><figure><figcaption>Canvas overview</figcaption><a href="overview.png"><img src="overview.png" alt="Complete definition"></a></figure>
<figure><figcaption>Controls at reading zoom</figcaption><a href="detail.png"><img src="detail.png" alt="Component and control detail"></a></figure></html>
"@
    [IO.File]::WriteAllText("$staging\Review.html",$page)
    [IO.Directory]::Move($staging, $final)
    Write-Output $final
    if ($interactive) { Invoke-Item -LiteralPath $final }
} finally {
    $env:NUCLEI_LAYOUT_REQUEST = $previousRequest
}
