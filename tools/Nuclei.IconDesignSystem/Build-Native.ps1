param([Parameter(Mandatory)][string]$OutputDirectory,[Parameter(Mandatory)][string]$AssetName,[single]$Mix=0.45)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../Resolve-RhinoRoot.ps1')
$rhino9Root = Resolve-RhinoRoot -Major 9
foreach($assemblyPath in @('System/RhinoCommon.dll','System/Eto.dll','Plug-ins/Grasshopper2/net8.0/GrasshopperIO.dll','Plug-ins/Grasshopper2/net8.0/Grasshopper2.dll')){
 [void][Reflection.Assembly]::LoadFrom((Join-Path $rhino9Root $assemblyPath))
}
$sdk=[Grasshopper2.UI.Icon.Vector.VectorIcon].Assembly
foreach($type in $sdk.GetTypes() | Where-Object { $_.Namespace -eq 'Grasshopper2.UI.Icon.Vector' -and [GrasshopperIO.IStorable].IsAssignableFrom($_) -and -not $_.IsAbstract }){[void][GrasshopperIO.IO]::RegisterRestorableType($type)}
$elements=[Grasshopper2.UI.Icon.Vector.VectorIcon].GetField('_elements','Instance,NonPublic')
function ColourContext($background){
 # Colour resolution only; no graphics, document or canvas is accessed.
 $context=[Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject([Grasshopper2.UI.Icon.IconContext])
 [Grasshopper2.UI.Icon.IconContext].GetField('<Background>k__BackingField','Instance,NonPublic').SetValue($context,$background)
 [Grasshopper2.UI.Icon.IconContext].GetField('<Palette>k__BackingField','Instance,NonPublic').SetValue($context,[Grasshopper2.UI.Icon.IconPalette]::Fallback)
 return $context
}
function Hex($colour){ '#{0:X2}{1:X2}{2:X2}' -f [int][Math]::Round($colour.R*255),[int][Math]::Round($colour.G*255),[int][Math]::Round($colour.B*255) }
function PaintProperties($icon){
 foreach($element in $elements.GetValue($icon)){
  foreach($paint in @($element.Style.Fill,$element.Style.Edge)){
   if($null -eq $paint){continue}
   foreach($property in $paint.GetType().GetProperties()){
    if($property.PropertyType -eq [Grasshopper2.UI.Icon.Vector.Kel]){[pscustomobject]@{paint=$paint;property=$property;colour=$property.GetValue($paint)}}
   }
  }
 }
}
function Expression($colour){
 $code=$colour.GetType().GetField('Code');if($null -ne $code){return $colour.GetType().Name+':'+$code.GetValue($colour)}
 $children=@($colour.GetType().GetFields('Instance,Public,NonPublic') | Where-Object { [Grasshopper2.UI.Icon.Vector.Kel].IsAssignableFrom($_.FieldType) } | ForEach-Object { $_.Name+'='+ (Expression ($_.GetValue($colour))) })
 return $colour.GetType().Name+'('+($children -join ',')+')'
}
$light=ColourContext ([Eto.Drawing.Colors]::White);$dark=ColourContext ([Eto.Drawing.Color]::FromArgb(32,34,39))
function Snapshot($icon){@(PaintProperties $icon | ForEach-Object { (Expression $_.colour)+'|'+(Hex ($_.colour.Resolve($light)))+'|'+(Hex ($_.colour.Resolve($dark))) }) -join ';'}
function Export($icon,$file,$context){foreach($p in @(PaintProperties $icon)){$resolved=$p.colour.Resolve($context);$backing=$p.paint.GetType().GetField(('<'+$p.property.Name+'>k__BackingField'),'Instance,NonPublic');if(!$backing){throw 'Missing paint backing field'};$backing.SetValue($p.paint,[Grasshopper2.UI.Icon.Vector.Kel]::Make($resolved))};[IO.File]::WriteAllText($file,$icon.ToSvgXml())}
$folder=(Resolve-Path $OutputDirectory).Path;$source=Join-Path $folder ($AssetName+'.svg');$native=Join-Path $folder ($AssetName+'.ghicon')
$icon=[Grasshopper2.UI.Icon.Vector.SvgIcon]::FromXml([IO.File]::ReadAllText($source));$changed=0
foreach($p in @(PaintProperties $icon)){
 $code=$p.colour.GetType().GetField('Code');if($null -eq $code -or $code.GetValue($p.colour).ToString() -ne 'AnalysisShine'){continue}
 $blend=[Grasshopper2.UI.Icon.Vector.Kel]::Make([Grasshopper2.UI.Icon.Vector.Kel]::Make([Grasshopper2.UI.Icon.SpecialColour]::AnalysisShine),[Grasshopper2.UI.Icon.Vector.Kel]::Make([Grasshopper2.UI.Icon.SpecialColour]::AnalysisLight),[Grasshopper2.UI.Icon.Vector.Nem]::Make($Mix))
 $backing=$p.paint.GetType().GetField(('<'+$p.property.Name+'>k__BackingField'),'Instance,NonPublic');$backing.SetValue($p.paint,$blend);$changed++
}

$before=Snapshot $icon;$svgBefore=$icon.ToSvgXml();[GrasshopperIO.IO]::WriteStorableToFile($icon,$native)
$loaded=[Grasshopper2.UI.Icon.AbstractIcon]::FromFile($native)
if((Snapshot $loaded) -cne $before -or $loaded.ToSvgXml() -cne $svgBefore){throw 'Native mixed palette roundtrip changed geometry, colours or expressions'}
Export ([Grasshopper2.UI.Icon.AbstractIcon]::FromFile($native)) (Join-Path $folder ($AssetName+'.light.svg')) $light
Export ([Grasshopper2.UI.Icon.AbstractIcon]::FromFile($native)) (Join-Path $folder ($AssetName+'.dark.svg')) $dark
$proof=@(PaintProperties $loaded | Where-Object { $_.colour.GetType().Name -eq 'KelMixed' } | ForEach-Object { [ordered]@{expression=(Expression $_.colour);light=(Hex ($_.colour.Resolve($light)));dark=(Hex ($_.colour.Resolve($dark)))} })
if($proof.Count -ne $changed){throw 'Mixed colours did not survive native reload'}
$report=[ordered]@{sdk=$sdk.FullName;pilot=[ordered]@{source=($AssetName+'.svg');native=($AssetName+'.ghicon');type=$loaded.GetType().FullName;size='24x24';geometryStyleRoundtrip='PASS';semanticColourRoundtrip='PASS';colourExpressionRoundtrip='PASS';sha256=(Get-FileHash $native -Algorithm SHA256).Hash};palette=[ordered]@{paleMix=$Mix;changedPaints=$changed;proof=$proof};limitation='Native colour-expression and SVG preview verification; no live canvas or production integration.'}
$report | ConvertTo-Json -Depth 10 | Set-Content (Join-Path $folder 'verification.json') -Encoding utf8
Write-Output "$AssetName : PASS ($changed mixed pale paints)"
