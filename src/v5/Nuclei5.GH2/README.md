# Experimental Nuclei 5 adapter for Grasshopper 2

Use the [V5 prerequisites](../README.md) and the Grasshopper2 NuGet SDK 9.0.26300.9401. Run in PowerShell from the repository root. Keep the existing V4 source tree and icon validation scripts in place for the production icon check.

## Standard adapter

```powershell
$flags = @('-c','Release','-m:1','-p:SkipGrasshopperInstall=true','-p:InstallToGrasshopper=false','-p:BuildYakPackage=false','-p:UseSharedCompilation=false')
$project = 'src/v5/Nuclei5.GH2/Nuclei5.GH2.csproj'
dotnet build $project @flags
```

Check for Nuclei5.GH2.rhp and its dependencies under bin/Release/net8.0-windows in the adapter project. The project copies Examples/Slime_Intro.ghz into the output. Keep this file when rebuilding.

## Standalone host

The following commands replace the standard adapter output with an embedded build. Run them in a separate clean checkout if you need both variants at once. Set the same flags and project variable first.

```powershell
dotnet build $project @flags -p:NucleiStandalone=true -t:Rebuild
if ($LASTEXITCODE) { throw 'Inner adapter build failed' }
$inner = (Resolve-Path 'src/v5/Nuclei5.GH2/bin/Release/net8.0-windows/Nuclei5.GH2.rhp').Path
dotnet build src/v5/Nuclei5.GH2.StandaloneHost/Nuclei5.GH2.StandaloneHost.csproj @flags "-p:NucleiGh2InnerPath=$inner"
```

The host project produces Nuclei5.GH2.Host.rhp. These are source build instructions only. Packaging metadata, installation and live GH2 qualification are outside this snapshot.
