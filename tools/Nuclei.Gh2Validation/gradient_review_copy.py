"""Create a local 07 review copy with the exact embedded image extracted to PNG."""
import os, json, traceback, clr, System
from System.Reflection import BindingFlags
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']; result={'status':'blocked','scope':'07 local review copy with native GH2 sampler'}
old=new=loader=reopened=None
def progress(s): System.IO.File.WriteAllText(os.path.join(root,'progress.txt'),s)
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    from System.Drawing.Imaging import ImageFormat
    from System.Threading import CancellationTokenSource
    progress('extracting original image and definition')
    archive=GH_Archive(); old=GH_Document()
    if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(old,'Definition'): raise Exception('source extraction failed')
    hits=[o for o in old.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
    if len(hits)!=1: raise Exception('original sampler ambiguous')
    sampler=hits[0]; bitmap=sampler.Image
    if not sampler.ImageSaveInFile or bitmap is None or bitmap.Width!=1920 or bitmap.Height!=1080: raise Exception('embedded image missing or wrong dimensions')
    image_path=os.path.join(root,'07-gradient-image.png'); bitmap.Save(image_path,ImageFormat.Png)
    sha=System.Security.Cryptography.SHA256.Create()
    try: digest=''.join(format(int(x),'02X') for x in sha.ComputeHash(System.IO.File.ReadAllBytes(image_path)))
    finally: sha.Dispose()
    if digest!='DBD5DACF8B7F502BED53753ADE2E96C5302A78352496545E06975A2F13294585': raise Exception('extracted image differs from prior independently captured PNG')
    result['image']={'path':image_path,'sha256':digest,'width':1920,'height':1080,'embedded_in_ghz':False}
    progress('converting definition')
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    new=method.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
    if new is None: raise Exception('conversion failed')
    hits=[o for o in new.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='Grasshopper2.Parameters.Special.ImageSamplerObject']
    if len(hits)!=1: raise Exception('converted sampler ambiguous')
    target=hits[0]; uri=System.Uri(image_path).AbsoluteUri; target.ImageUri=uri; target.Expire()
    await_method=target.GetType().GetMethod('AwaitFilteredSource',BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    if await_method is None: raise Exception('image readiness API unavailable')
    progress('loading extracted image'); cts=CancellationTokenSource(10000)
    try: info=await_method.Invoke(target,System.Array[object]([cts.Token]))
    finally: cts.Dispose()
    if info is None: raise Exception('image source unavailable')
    error_property=info.GetType().GetProperty('Error',BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
    if error_property is None: raise Exception('image error state unavailable')
    error=error_property.GetValue(info)
    if error is not None: raise Exception('image source error: '+str(error))
    if str(target.ImageUri)!=uri: raise Exception('image URI changed')
    destination=os.path.join(root,'07_Gradient_Map_REVIEW.ghz'); progress('saving review copy')
    if not DocumentIO(new,False,False,True,False).SaveCopy(destination,FileContents.Small,getattr(BackupMethod,'None'),None): raise Exception('SaveCopy failed')
    new.Close(); new=None; prior=list(Document.AllDocuments); loader=Document.NewInertDocument()
    progress('reopening review copy')
    if not DocumentIO(loader,False,False,True,False).Open(destination,System.Array[Document]([]),None): raise Exception('reopen failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior) and d.File is not None and str(d.File.Path)==destination]
    if len(found)!=1: raise Exception('reopened definition ambiguous')
    reopened=found[0]; hits=[o for o in reopened.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='Grasshopper2.Parameters.Special.ImageSamplerObject']
    if len(hits)!=1 or str(hits[0].ImageUri)!=uri: raise Exception('reopened image URI differs')
    result['review_path']=destination; result['image_uri']=uri
    note=("07 Gradient Map - review copy\r\n\r\n"
          "Open 07_Gradient_Map_REVIEW.ghz in Rhino 9 Grasshopper 2. "
          "The image uses the absolute path below; keep the PNG in place.\r\n"+image_path+"\r\n\r\n"
          "Native GH2 image sampling is approximate compared with GH1. "
          "The full graph and viewport have not been verified by this preparation.\r\n\r\n"
          "The matching adapter and its dependencies are in gh2; the matching GH1 assembly and dependencies are in gh1/Libraries. "
          "Ensure the matching Nuclei GH2 plugin is loaded through GH2 plugin discovery before opening the file. "
          "This bundle does not install or activate it.\r\n")
    System.IO.File.WriteAllText(os.path.join(root,'README-review.txt'),note)
    result['status']='pass'; result['limitations']=['Image path is local and absolute; keep PNG in this location.',
       'GH2 native image sampling is approximate relative to GH1; full graph and viewport are not verified by this operation.',
       'Requires the matching Nuclei GH2 plugin to be loaded.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if reopened is not None: reopened.Close()
        if loader is not None: loader.Close()
        if new is not None: new.Close()
        if old is not None: old.Dispose()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'gradient-review-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
