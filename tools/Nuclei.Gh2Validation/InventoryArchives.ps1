[CmdletBinding()]
param([string]$Directory = 'C:\Nuclei\examples\v4')
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$run = Join-Path $repo ('development\gh2-validation\scratch\archive-inventory-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $run | Out-Null
$output = Join-Path $run 'summary.json'
$summary = @{ status = 'blocked'; run = $run; scope = 'read-only GH1 archive preflight';
    replay = "powershell -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Directory `"$Directory`""; files = @() }
try {
    $ghio = [Reflection.Assembly]::LoadFrom('C:\Program Files\Rhino 9\Plug-ins\Grasshopper\GH_IO.dll')
    $files = @(Get-ChildItem -LiteralPath $Directory -Filter '*.gh' -File | Sort-Object Name)
    foreach ($file in $files) {
        $before = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        $archive = [Activator]::CreateInstance($ghio.GetType('GH_IO.Serialization.GH_Archive'))
        if (-not $archive.ReadFromFile($file.FullName)) { throw "Unreadable archive: $($file.Name)" }
        $definition = $archive.GetRootNode.FindChunk('Definition')
        $objects = if ($null -ne $definition) { $definition.FindChunk('DefinitionObjects') } else { $null }
        if ($null -eq $objects) { throw "Missing object table: $($file.Name)" }
        $records = @()
        foreach ($entry in $objects.Chunks) {
            if ($entry.Items.Count -eq 0 -or $null -eq $entry.Items[0].InternalData) { continue }
            $id = [string]$entry.Items[0].InternalData
            if ($id -notmatch '^[0-9a-fA-F-]{36}$') { continue }
            $container = $entry.FindChunk('Container')
            $name = if ($null -ne $container) { $container.GetString('Name') } else { $null }
            $records += @{ id = $id; name = $name }
        }
        $after = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
        if ($before -ne $after) { throw "Original changed during inventory: $($file.Name)" }
        $summary.files += @{ path = $file.FullName; sha256 = $before; objects = $records }
    }
    $summary.count = $files.Count
    $summary.status = if ($files.Count -eq 18) { 'pass_preflight' } else { 'inventory_mismatch' }
    $summary.firstUnrun = 'GH1 runtime inventory and GH2 conversion, topology and bounded solves'
} catch { $summary.reason = $_.Exception.ToString() }
finally {
    $summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath ($output + '.tmp') -Encoding UTF8
    Move-Item -LiteralPath ($output + '.tmp') -Destination $output
    Write-Output "Summary: $output"
    Write-Output "Replay: $($summary.replay)"
}
if ($summary.status -ne 'pass_preflight') { exit 2 }
