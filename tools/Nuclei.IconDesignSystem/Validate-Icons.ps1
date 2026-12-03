[CmdletBinding()]
param([string]$SourcePath,[switch]$Production,[switch]$Approved,[string[]]$LegacyFillPaints=@())
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'));$system=Join-Path $repo 'design/nuclei-icons';$tokens=Get-Content (Join-Path $system 'tokens.json') -Raw | ConvertFrom-Json
function File-Hash([string]$file){$stream=[IO.File]::OpenRead($file);$algorithm=[Security.Cryptography.SHA256]::Create();try{return ([BitConverter]::ToString($algorithm.ComputeHash($stream))).Replace('-','')}finally{$stream.Dispose();$algorithm.Dispose()}}
function Check-Source([string]$file,[bool]$approvedSource,[string[]]$legacy){
 $settings=New-Object Xml.XmlReaderSettings;$settings.DtdProcessing=[Xml.DtdProcessing]::Prohibit;$settings.XmlResolver=$null
 $reader=[Xml.XmlReader]::Create($file,$settings);$xml=New-Object Xml.XmlDocument;$xml.XmlResolver=$null
 try{$xml.Load($reader)}finally{$reader.Dispose()}
 $svg=$xml.DocumentElement
 if($svg.LocalName -ne 'svg' -or $svg.NamespaceURI -ne 'http://www.w3.org/2000/svg' -or $svg.GetAttribute('viewBox') -ne $tokens.canvas.viewBox -or $svg.GetAttribute('width') -ne '24' -or $svg.GetAttribute('height') -ne '24'){throw "Invalid 24-unit canvas: $file"}
 $allowed='svg','title','desc','path','rect','circle','ellipse','line','polyline','polygon';$shapes='path','rect','circle','ellipse','line','polyline','polygon';$gloss=$false
 foreach($node in $xml.SelectNodes('//*')){
  if($node.LocalName -notin $allowed){throw "Unsupported/raster/text element $($node.LocalName): $file"}
  foreach($attribute in $node.Attributes){if($attribute.LocalName -in @('href','style','transform','opacity','filter','mask','clip-path','class','id')){throw "Unsupported style or external dependency $($attribute.Name): $file"}}
  if($node.LocalName -notin $shapes){continue}
  if(!$node.HasAttribute('fill')){throw "Implicit fill is forbidden: $file"}
  foreach($key in @('fill','stroke')){if(!$node.HasAttribute($key)){continue};$paint=$node.GetAttribute($key);if($paint -eq 'none'){continue};if($paint -notin $tokens.semanticPaints -and !($key -eq 'fill' -and $approvedSource -and $paint -in $legacy)){throw "Off-palette $key $paint : $file"};if($paint -eq 'gh:Shine'){$gloss=$true}}
  if($node.HasAttribute('stroke') -and $node.GetAttribute('stroke') -ne 'none'){
   $width=0.0;if(![double]::TryParse($node.GetAttribute('stroke-width'),[Globalization.NumberStyles]::Float,[Globalization.CultureInfo]::InvariantCulture,[ref]$width) -or $width -notin @($tokens.strokeWidths.PSObject.Properties | ForEach-Object {$_.Value})){throw "Off-scale stroke width: $file"}
   if($node.GetAttribute('stroke') -notin $tokens.contourPaints){throw "Invalid contour paint: $file"}
   if($node.GetAttribute('stroke') -eq 'gh:Shine' -and $width -ne 0.5 -and !($width -eq 1 -and $node.GetAttribute('fill') -eq 'gh:Shine')){throw "White contour is not a reflection or separation halo: $file"}
  }
  foreach($key in @('stroke-linecap','stroke-linejoin')){if($node.HasAttribute($key) -and $node.GetAttribute($key) -ne 'round'){throw "Non-rounded line ending: $file"}}
  if($node.LocalName -eq 'path' -and $node.GetAttribute('d') -match '(?i)nan|infinity'){throw "Invalid path coordinates: $file"}
 }
 if(!$approvedSource -and !$gloss){throw "New icons require a reflection: $file"}
}
if($Production){
 $family=Get-Content (Join-Path $system 'approved-family.json') -Raw | ConvertFrom-Json
 $manifest=Get-Content (Join-Path $repo 'Nuclei-v4/Nuclei4.GH2/Icons/Components/manifest.json') -Raw | ConvertFrom-Json
 if($tokens.version -ne $manifest.designSystemVersion -or $tokens.version -ne $family.version){throw 'Design-system versions differ'}
 if($manifest.assets.Count -ne $family.icons.Count){throw 'Native assets lack an approved design-system record'}
 $source=Get-Content (Join-Path $repo 'Nuclei-v4/Nuclei4.GH2/Gh2ComponentIcons.cs') -Raw
 $mappings=[regex]::Matches($source,'case "([^"]+)": return Load\("([^"]+)"\);')
 if($mappings.Count -ne @($manifest.assets.components).Count){throw 'Component mappings and approved assets differ'}
 if($manifest.artworks -ne $manifest.assets.Count -or $manifest.mappedTypes -ne $mappings.Count){throw 'Manifest totals do not match registered resources/types'}
 $classes=@();foreach($file in Get-ChildItem (Join-Path $repo 'Nuclei-v4/Nuclei4.GH2') -Filter '*.cs'){$text=Get-Content $file.FullName -Raw;foreach($match in [regex]::Matches($text,'\b(?:(?:public|internal|private|protected|sealed|abstract|partial)\s+)*class\s+(\w+)\s*:\s*([\w.]+)')){$classes+=@{name=$match.Groups[1].Value;base=($match.Groups[2].Value -split '\.')[-1];abstract=($match.Value -match '\babstract\b')}}}
 $bases=@('NucleiGh2Component','NucleiGh2ModularComponent');do{$added=$false;foreach($class in $classes){if($class.base -in $bases -and $class.name -notin $bases){$bases+=$class.name;$added=$true}}}while($added)
 foreach($class in $classes | Where-Object { !$_.abstract -and $_.base -in $bases }){if($class.name -notin @($manifest.assets.components)){throw "Component has no approved icon mapping: $($class.name)"}}
 foreach($asset in $manifest.assets){
  $reference=@($family.icons | Where-Object artwork -eq $asset.artwork);if($reference.Count -ne 1 -or !$asset.approved -or !$reference[0].approved){throw "Missing approval record: $($asset.artwork)"};$reference=$reference[0]
  if($asset.designSystemVersion -ne $tokens.version){throw 'Asset uses another design-system version'}
  $native=Join-Path $repo ('Nuclei-v4/Nuclei4.GH2/Icons/Components/'+$asset.artwork+'.ghicon');$svg=Join-Path $repo $asset.source
  if((File-Hash $native) -ne $asset.sha256 -or $asset.sha256 -ne $reference.nativeSha256){throw "Native asset drift: $($asset.artwork)"}
  if((File-Hash $svg) -ne $asset.sourceSha256 -or $asset.sourceSha256 -ne $reference.sourceSha256){throw "Source geometry/style drift: $($asset.artwork)"}
  Check-Source $svg $true @($reference.legacyFillPaints)
  foreach($component in $asset.components){$match=@($mappings | Where-Object { $_.Groups[1].Value -eq $component -and $_.Groups[2].Value -eq $asset.artwork });if($match.Count -ne 1){throw "Wrong mapping: $component"}}
 }
 if(@(Get-ChildItem (Join-Path $repo 'Nuclei-v4/Nuclei4.GH2/Icons/Components') -Filter '*.ghicon').Count -ne $manifest.assets.Count){throw 'Unregistered native artwork file'}
 foreach($frozenInput in $family.frozenInputs){if((File-Hash (Join-Path $repo $frozenInput.path)) -ne $frozenInput.sha256){throw "Shared design-system input changed without a version review: $($frozenInput.path)"}}
 Write-Output "Icon design system PASS: $($family.icons.Count) approved artworks / $($mappings.Count) mappings."
}else{if(!$SourcePath){throw 'Specify -SourcePath or -Production'};Check-Source ([IO.Path]::GetFullPath($SourcePath)) ([bool]$Approved) $LegacyFillPaints;Write-Output "Icon source PASS: $SourcePath"}
