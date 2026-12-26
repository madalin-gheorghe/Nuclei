param([string]$Inventory=([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\development\gh2-validation\scratch\interfaces-20261202\solver-archive-inventory.json'))))
$ErrorActionPreference='Stop'
Add-Type -Path 'C:\Program Files\Rhino 9\Plug-ins\Grasshopper2\net8.0\GrasshopperIO.dll'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$assembly=[Reflection.Assembly]::LoadFrom("$repo\src\v4\Nuclei4.GH2\bin\Release\net8.0-windows\Nuclei4.GH2.rhp")
$prepare=$assembly.GetType('Nuclei4.GH2.Gh2SolverArchiveUpgrade').GetMethod('Prepare',[Reflection.BindingFlags]'Static,NonPublic')
$data=Get-Content $Inventory -Raw | ConvertFrom-Json
$results=@()
foreach($row in $data.solvers){
 $zip=[IO.Compression.ZipFile]::OpenRead($row.path)
 try{
  $stream=$zip.GetEntry('Document.root').Open()
  try{$root=[GrasshopperIO.IO]::ReadNodeFromStream($stream,$null)}finally{$stream.Dispose()}
  $objects=$root.FindNode([GrasshopperIO.Name]::new('Objects'))
  foreach($blob in $objects.Nodes){
   if(@($blob.Items | Where-Object {$_.Value.RawData -eq 'Nuclei4.GH2.SolverGpu'}).Count -eq 0){continue}
   $old=$blob.FindNode([GrasshopperIO.Name]::new('obj'))
   $p=$old.FindNode([GrasshopperIO.Name]::new('Parameters'))
   if($p.FindNode([GrasshopperIO.Name]::new('in')).NodeCount -ne 8){continue}
   try{
    $new=$prepare.Invoke($null,@($old))
    $np=$new.FindNode([GrasshopperIO.Name]::new('Parameters'))
    foreach($side in 'in','out'){
     $map=if($side -eq 'in'){@(4,2,0,1,7)}else{@(1,0,3)}
     $before=$p.FindNode([GrasshopperIO.Name]::new($side));$after=$np.FindNode([GrasshopperIO.Name]::new($side))
     if($after.NodeCount -ne $map.Count){throw 'Wrong schema width'}
     for($i=0;$i -lt $map.Count;$i++){
      $a=$before.FindNode([GrasshopperIO.Name]::new('i',$map[$i]));$b=$after.FindNode([GrasshopperIO.Name]::new('i',$i))
      foreach($key in 'id','UserName'){
       if($a.FindItem([GrasshopperIO.Name]::new($key)).RawData -ne $b.FindItem([GrasshopperIO.Name]::new($key)).RawData){throw "Changed $side $i $key"}
      }
      foreach($direction in 'Inputs','Outputs'){
       $aIds=$a.FindNode([GrasshopperIO.Name]::new($direction)).FindItem([GrasshopperIO.Name]::new('Ids')).RawData
       $bIds=$b.FindNode([GrasshopperIO.Name]::new($direction)).FindItem([GrasshopperIO.Name]::new('Ids')).RawData
       if(($aIds -join ',') -ne ($bIds -join ',')){throw "Changed $side $i $direction"}
      }
     }
    }
    $results+=@{path=$row.path;status='pass'}
   }catch{$results+=@{path=$row.path;status='failed';reason=$_.Exception.ToString()}}
  }
 }finally{$zip.Dispose()}
}
$out=Join-Path (Split-Path $Inventory) 'archive-upgrade-structural.json'
$results | ConvertTo-Json -Depth 6 | Set-Content $out
$failed=@($results | Where-Object status -eq failed)
Write-Output "$($results.Count) old solvers checked; $($failed.Count) failures. $out"
if($failed.Count){$failed | Select-Object -First 1 | ConvertTo-Json;exit 1}
