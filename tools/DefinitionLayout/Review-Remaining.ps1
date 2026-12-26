[CmdletBinding()]
param([int[]]$Numbers = (10..18), [switch]$OpenReview, [string]$FromBatch)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
$stamp = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8)
$out = Join-Path $repo "development/gh2-layouts/scratch/Batch_$stamp"
$work = Join-Path $repo "development/gh2-validation/scratch/batch-$stamp"
$jobs = @(foreach ($number in ($Numbers | Sort-Object -Unique)) {
    $files = @(Get-ChildItem "$repo/development/gh2-layouts/scratch/Current_Definitions" -File -Filter ('{0:00}_*.ghz' -f $number))
    if ($files.Count -ne 1) { throw "Expected one GH2 source for example $number" }
    $file = $files[0]
    if ($FromBatch) { $file=Get-Item -LiteralPath (Join-Path (Join-Path $FromBatch $file.BaseName) $file.Name) }
    $ref = Get-Item -LiteralPath (Join-Path "$repo/examples/v4" ($file.BaseName+'.gh'))
    $folder = [IO.Directory]::CreateDirectory((Join-Path $work $file.BaseName)).FullName
    @{source=$file.FullName; reference=$ref.FullName; folder=$folder; staging=$folder; compact=$true; refine=[bool]$FromBatch; hash=(Get-FileHash $file.FullName).Hash}
})
if (!$jobs.Count) { throw 'Select at least one example.' }
$manifest = Join-Path $work 'batch.json'
[IO.File]::WriteAllText($manifest,(@{jobs=$jobs;tools=$PSScriptRoot;folder=$work;staging=$work} | ConvertTo-Json -Depth 4))
$previous = $env:NUCLEI_LAYOUT_REQUEST
$watch = [Diagnostics.Stopwatch]::StartNew()
$launchError = $null
try {
    $env:NUCLEI_LAYOUT_REQUEST = $manifest
    & "$PSScriptRoot/../Nuclei.Gh2Validation/RunInterfaceReview.ps1" -Mode definitionlayout -PluginDirectory "$env:LOCALAPPDATA/Nuclei/Grasshopper2" -TimeoutSeconds (180+120*$jobs.Count)
} catch {
    $launchError = $_
} finally { $env:NUCLEI_LAYOUT_REQUEST = $previous }
[IO.Directory]::CreateDirectory($out) | Out-Null
$rows = foreach ($job in $jobs) {
    $name = [IO.Path]::GetFileNameWithoutExtension($job.source)
    $title = [Net.WebUtility]::HtmlEncode($name)
    $report = Join-Path $job.folder 'review.json'
    if (!(Test-Path -LiteralPath $report) -or (Test-Path -LiteralPath (Join-Path $job.folder 'error.txt')) -or (Get-FileHash $job.source).Hash -ne $job.hash) {
        "<h2>$title</h2><p>Verification failed. See the run diagnostics.</p>"
        continue
    }
    $to = [IO.Directory]::CreateDirectory((Join-Path $out $name)).FullName
    foreach ($f in @("$name.ghz",'review.json','overview.png','detail.png')) {
        [IO.File]::Copy((Join-Path $job.folder $f),(Join-Path $to $f))
    }
    $link = [Uri]::EscapeDataString($name)
    $data = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
    $wireSummary = ''
    if ($FromBatch) {
        [IO.File]::Copy((Join-Path $job.folder 'workflow.png'),(Join-Path $to 'workflow.png'))
        $wireSummary = foreach ($kind in 'solver','preview') {
            $before = @($data.workflow_before | Where-Object {$_.kind -eq $kind -and [math]::Abs($_.delta) -lt 0.01}).Count
            $after = @($data.workflow_after | Where-Object {$_.kind -eq $kind -and [math]::Abs($_.delta) -lt 0.01}).Count
            "Horizontal $kind inputs $before &rarr; $after."
        }
        $wireSummary = ($wireSummary -join ' ')+" <a href='$link/workflow.png'>Solver and previews at reading zoom</a>"
    }
    $notes = [Net.WebUtility]::HtmlEncode(($data.notes -join ' '))
    "<h2>$title</h2><p><a href='$link/$link.ghz'>Definition</a> &middot; <a href='$link/detail.png'>Reading zoom</a> &middot; <a href='$link/review.json'>Checks and moves</a></p><p>$wireSummary $($data.significant_moves.Count) significant moves. $($data.changes.removed.Count) empty groups removed. $notes</p><a href='$link/overview.png'><img src='$link/overview.png' alt='$title overview'></a>"
}
$page = "<!doctype html><meta charset='utf-8'><title>GH2 layout reviews</title><style>body{font:16px system-ui;max-width:90rem;margin:auto;padding:2rem}img{max-width:100%}h2{margin-top:3rem}</style><h1>GH2 layout reviews</h1>"+($rows -join [Environment]::NewLine)
[IO.File]::WriteAllText("$out/Review.html",$page)
Write-Output "$out/Review.html"
Write-Output ("Elapsed {0:n1} seconds" -f $watch.Elapsed.TotalSeconds)
if ($OpenReview) { Invoke-Item -LiteralPath "$out/Review.html" }
if ($launchError) { throw $launchError }
if (@(Get-ChildItem $out -Directory).Count -ne $jobs.Count) { throw "Incomplete batch. Diagnostics in $work" }
