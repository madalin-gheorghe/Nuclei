$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'));$output=Join-Path $repo 'docs/gh2-icon-design-system-checks';[void][IO.Directory]::CreateDirectory((Join-Path $output 'negative'))
$valid=Join-Path $output 'example-voxel/ExampleVoxelPosition.svg';$source=[IO.File]::ReadAllText($valid);$validator=Join-Path $PSScriptRoot 'Validate-Icons.ps1'
& $validator -SourcePath $valid
$cases=[ordered]@{
 width=$source.Replace('stroke-width="0.75"','stroke-width="0.6"')
 literalColour=$source.Replace('gh:AnalysisDark','#A61E4D')
 whiteOutline=$source.Replace('stroke="gh:AnalysisDark" stroke-width="0.75"','stroke="gh:Shine" stroke-width="0.75"')
 themeOutline=$source.Replace('stroke="gh:AnalysisDark"','stroke="gh:AnalysisEdge"')
 raster=$source.Replace('</svg>','<image href="image.png"/></svg>')
 text=$source.Replace('</svg>','<text x="5" y="5">N</text></svg>')
 transform=$source.Replace('<path ','<path transform="translate(1 1)" ')
 canvas=$source.Replace('viewBox="0 0 24 24"','viewBox="0 0 48 48"')
 missingReflection=$source.Replace('gh:Shine','gh:AnalysisLight')
}
$results=@()
foreach($name in $cases.Keys){$file=Join-Path $output ('negative/'+$name+'.svg');[IO.File]::WriteAllText($file,$cases[$name]);$reason=$null;try{& $validator -SourcePath $file | Out-Null}catch{$reason=$_.Exception.Message};if(!$reason){throw "Validator accepted off-style case: $name"};$results+=@{case=$name;rejected=$true;reason=$reason}}
@{status='PASS';validTemplate=$true;negativeCases=$results;count=$results.Count} | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $output 'validation-tests.json') -Encoding utf8
Write-Output "PASS: valid template accepted; $($results.Count) off-style cases rejected."
