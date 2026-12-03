param([Parameter(Mandatory)][string]$SourcePath,[Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'Validate-Icons.ps1') -SourcePath $SourcePath
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'));$tokens=Get-Content (Join-Path $repo 'design/nuclei-icons/tokens.json') -Raw | ConvertFrom-Json
$name=[IO.Path]::GetFileNameWithoutExtension($SourcePath);[void][IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($OutputDirectory));$target=Join-Path $OutputDirectory ($name+'.svg')
if([IO.Path]::GetFullPath($SourcePath) -ne [IO.Path]::GetFullPath($target)){Copy-Item -LiteralPath $SourcePath -Destination $target}
& (Join-Path $PSScriptRoot 'Build-Native.ps1') -OutputDirectory $OutputDirectory -AssetName $name -Mix $tokens.paleMix
$receipt=@{designSystemVersion=$tokens.version;sourceSha256=(Get-FileHash -LiteralPath $target).Hash;nativeSha256=(Get-FileHash -LiteralPath (Join-Path $OutputDirectory ($name+'.ghicon'))).Hash;paleMix=$tokens.paleMix;approval='draft; visual comparison required';nativeVerification='verification.json'}
$receipt | ConvertTo-Json | Set-Content (Join-Path $OutputDirectory ($name+'.build.json')) -Encoding utf8
