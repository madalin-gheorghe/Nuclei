# Reconstruct the two preview projects in an isolated folder. No Rhino launch or deployment.
[CmdletBinding()]
param([switch]$UseExistingBase, [string]$RestoreSource)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$preview = $PSScriptRoot
$v5 = Split-Path $preview -Parent
$repo = [IO.Path]::GetFullPath((Join-Path $v5 '../..'))
$destination = Join-Path $repo ('development/preview-rebuild/scratch/' + [guid]::NewGuid().ToString('N'))
$baseAssembly = Join-Path $v5 'Nuclei5/bin/Release/net7.0-windows'
$intermediate = 'obj/Release/net7.0-windows'
$buildOptions = @('-c','Release','-m:1','-p:SkipGrasshopperInstall=true','-p:InstallToGrasshopper=false',
                  '-p:UseSharedCompilation=false','-p:NuGetAudit=false')
if ($RestoreSource) { $buildOptions += "-p:RestoreSources=$RestoreSource" }

function Invoke-NucleiBuild([string]$Project, [string]$Framework) {
    & dotnet build $Project -f $Framework @buildOptions
    if ($LASTEXITCODE -ne 0) { throw "Build failed for $Project" }
}
function Copy-NucleiInputs([string]$Manifest, [string]$To, [string[]]$Sources) {
    $count = 0
    foreach ($row in Get-Content -LiteralPath $Manifest) {
        if ($row -notmatch '^([a-fA-F0-9]{64})  ([a-zA-Z0-9_.-]+\.(?:cso|resources))$') { throw "Malformed entry in $Manifest" }
        $digest = $Matches[1]
        $name = $Matches[2]
        $file = $name -replace '^Nuclei5\.GpuShaders\.', ''
        $selected = $null
        foreach ($folder in $Sources) {
            $inputFile = Join-Path $folder $file
            if ((Test-Path -LiteralPath $inputFile -PathType Leaf) -and (Get-FileHash -LiteralPath $inputFile).Hash -eq $digest) {
                $selected = $inputFile
                break
            }
        }
        if (!$selected) { throw "No matching input for $name" }
        Copy-Item -LiteralPath $selected -Destination (Join-Path $To $name)
        $count++
    }
    Write-Host "Verified $count inputs for $To"
}

Push-Location $repo
try {
    if (!$UseExistingBase) { Invoke-NucleiBuild "$v5/Nuclei5/Nuclei5.csproj" 'net7.0-windows' }
    foreach ($name in 'references','shaders','resources','additional','component/Properties','package') {
        New-Item -ItemType Directory -Path "$destination/$name" | Out-Null
    }
    foreach ($file in 'Nuclei5.Core.dll','Nuclei5.Display.Abstractions.dll','Nuclei5.Gpu.Abstractions.dll','Nuclei5.Gpu.D3D11.dll') {
        Copy-Item -LiteralPath "$baseAssembly/$file" -Destination "$destination/references"
    }
    Copy-Item -Path "$baseAssembly/Vortice*.dll","$baseAssembly/SharpGen*.dll" -Destination "$destination/references"
    Copy-Item -LiteralPath "$preview/verify","$preview/renderer" -Recurse -Destination $destination
    Invoke-NucleiBuild "$destination/verify/Verify.csproj" 'net8.0-windows'
    & dotnet "$destination/verify/bin/Release/net8.0-windows/Verify.dll" $preview "$destination/additional"
    if ($LASTEXITCODE -ne 0) { throw 'Renderer shader verification failed' }
    $sources = @("$destination/additional","$v5/Nuclei5/$intermediate/GpuShaders",
                 "$v5/Nuclei5.Gpu.D3D11/$intermediate/GpuShaders","$v5/Nuclei5.Display.D3D11/$intermediate/GpuShaders",
                 "$v5/Nuclei5/$intermediate")
    Copy-NucleiInputs "$preview/renderer-shaders.sha256" "$destination/shaders" $sources
    Copy-NucleiInputs "$preview/component-resources.sha256" "$destination/resources" $sources
    Invoke-NucleiBuild "$destination/renderer/Renderer.csproj" 'net7.0-windows'
    Copy-Item -LiteralPath "$destination/renderer/bin/Release/net7.0-windows/Nuclei5.Display.D3D11.dll" -Destination "$destination/package"
    Copy-Item -Path "$v5/Nuclei5/*.cs","$v5/Nuclei5/Nuclei.ico" -Destination "$destination/component"
    Copy-Item -Path "$v5/Nuclei5/Properties/*.cs" -Destination "$destination/component/Properties"
    Copy-Item -Path "$preview/component/*.cs","$preview/component/*.csproj" -Destination "$destination/component" -Force
    Invoke-NucleiBuild "$destination/component/Nuclei5.csproj" 'net7.0-windows'
    Write-Host "Renderer and GH1 component rebuilt in $destination"
    Write-Host 'Local build check only. No package or installation was created.'
} finally { Pop-Location }
