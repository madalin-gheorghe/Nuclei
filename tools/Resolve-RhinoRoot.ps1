function Resolve-RhinoRoot {
    param(
        [Parameter(Mandatory)]
        [ValidateSet(8, 9)]
        [int]$Major,
        [string]$Root
    )

    $variable = "NUCLEI_RHINO${Major}_ROOT"
    if (-not $Root) {
        $Root = [Environment]::GetEnvironmentVariable($variable)
    }

    if (-not $Root) {
        $programFiles = [Environment]::GetFolderPath('ProgramFiles')
        $Root = Join-Path $programFiles "Rhino $Major"
        if ($Major -eq 9 -and -not (Test-Path -LiteralPath (Join-Path $Root 'System/Rhino.exe') -PathType Leaf)) {
            $Root = Join-Path $programFiles 'Rhino 9 WIP'
        }
    }

    $Root = [IO.Path]::GetFullPath($Root)
    if (-not (Test-Path -LiteralPath (Join-Path $Root 'System/Rhino.exe') -PathType Leaf)) {
        throw "Rhino $Major was not found at '$Root'. Set $variable to its installation directory."
    }
    return $Root
}

function Resolve-RhinoValidationPaths {
    param([string]$RhinoExe, [string]$GrasshopperDll)

    if ($RhinoExe) {
        $RhinoExe = [IO.Path]::GetFullPath($RhinoExe)
        $root = Split-Path -Parent (Split-Path -Parent $RhinoExe)
    } else {
        $root = Resolve-RhinoRoot -Major 9
        $RhinoExe = Join-Path $root 'System/Rhino.exe'
    }

    if (-not $GrasshopperDll) {
        $GrasshopperDll = Join-Path $root 'Plug-ins/Grasshopper/Grasshopper.dll'
    }

    return @{
        RhinoExe = $RhinoExe
        GrasshopperDll = [IO.Path]::GetFullPath($GrasshopperDll)
    }
}
