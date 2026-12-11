"""Fresh-document GH2 image URI controls and save/reopen diagnostic."""
import clr, json, os, traceback
import System
from System.Reflection import BindingFlags

root=System.Environment.GetEnvironmentVariable('NUCLEI_SAMPLER_DATA_URI_ROOT')
result={'status':'blocked','scope':'isolated GH2 sampler file/data URI controls and save/reopen'}
old=new=loader=reopened=None
try:
    import Grasshopper
    clr.AddReference('Grasshopper2'); clr.AddReference('GH_IO')
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Parameters import Param_Point
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, SolutionMode
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    from Grasshopper2.Parameters.Special import ImageSamplerObject
    from Rhino.Geometry import Point3d
    from System.Drawing import Bitmap, Color
    from System.Drawing.Imaging import ImageFormat
    from System.Threading import CancellationTokenSource
    path=os.path.join(root,'uri-fixture.png'); bitmap=Bitmap(2,2)
    for x,y,c in ((0,0,Color.Black),(1,0,Color.Red),(0,1,Color.Blue),(1,1,Color.White)): bitmap.SetPixel(x,y,c)
    bitmap.Save(path,ImageFormat.Png); bitmap.Dispose()
    data=System.IO.File.ReadAllBytes(path); uri='data:image/png;base64,'+System.Convert.ToBase64String(data)
    result['image']={'bytes':len(data),'width':2,'height':2}
    flags=BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
    method=clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    def create_document():
        legacy=GH_Document(); archive=GH_Archive()
        if not archive.ReadFromFile(os.path.join(root,'07_Gradient Map.gh')) or not archive.ExtractObject(legacy,'Definition'):
            raise Exception('archive extraction failed')
        legacy.Enabled=False
        candidates=[o for o in legacy.Objects if str(o.GetType().FullName)=='Grasshopper.Kernel.Special.GH_ImageSampler']
        if len(candidates)!=1: raise Exception('GH1 sampler ambiguous')
        sampler=candidates[0]
        for obj in list(legacy.Objects):
            if not System.Object.ReferenceEquals(obj,sampler): legacy.RemoveObject(obj,False)
        sampler.RemoveAllSources(); source=Param_Point(); legacy.AddObject(source,False); sampler.AddSource(source)
        converted=method.Invoke(None,System.Array[object]([IGH_Document(legacy),MigrationLevel.Total]))
        if converted is None: raise Exception('conversion failed')
        return legacy,converted
    def graph(doc,expected=None):
        objects=list(doc.Objects.PrimaryAndSecondary)
        candidates=[o for o in objects if str(o.GetType().FullName)=='Grasshopper2.Parameters.Special.ImageSamplerObject'
                    and (expected is None or str(o.InstanceId)==expected)]
        if len(candidates)!=1: raise Exception('GH2 sampler ambiguous')
        target=candidates[0]; ids=list(target.Inputs)
        if len(ids)!=1: raise Exception('sampler source count differs')
        sources=[o for o in objects if str(o.InstanceId)==str(ids[0])]
        if len(sources)!=1: raise Exception('sampler source ambiguous')
        return target,sources[0]
    def source_property(obj,name):
        prop=obj.GetType().GetProperty(name,flags)
        if prop is None: return {'available':False}
        try:
            value=prop.GetValue(obj)
            return {'available':True,'value':None if value is None else str(value)}
        except: return {'available':False,'error':traceback.format_exc()}
    def capture(doc,target,source,label):
        entry={'label':label,'uri_kind':('data' if str(target.ImageUri).startswith('data:') else 'other'),'samples':[]}
        try:
            await_method=target.GetType().GetMethod('AwaitFilteredSource',flags)
            if await_method is None: raise Exception('AwaitFilteredSource unavailable')
            cts=CancellationTokenSource(10000)
            try: info=await_method.Invoke(target,System.Array[object]([cts.Token]))
            finally: cts.Dispose()
            entry['source_present']=info is not None
            if info is not None:
                entry['source_error']=source_property(info,'Error')
                entry['source_phase']=source_property(info,'Phase')
            for u,v in ((0.25,0.25),(0.75,0.75)):
                sample={'uv':[u,v]}; entry['samples'].append(sample)
                p=Point3d(u,v,0); source.Set(System.Array[Point3d]([p])); source.Expire(); target.Expire()
                sol=doc.Solution.StartWait(CancellationTokenSource(),SolutionMode.Regular)
                if str(sol.Phase)!='Completed': raise Exception('solution incomplete')
                effective=list(source.State.Data.Tree().NonNullPears)
                if len(effective)!=1 or effective[0].Item!=p: raise Exception('coordinate input mismatch')
                tree=target.State.Data.Tree(); pears=[] if tree is None else list(tree.NonNullPears)
                sample['count']=len(pears); sample['paths']=[] if tree is None else [str(x) for x in tree.Paths]
                if len(pears)==1:
                    c=pears[0].Item; sample['color_type']=str(c.GetType().FullName)
                    sample['space']=str(c.Space); sample['channels']=[float(c[i]) for i in range(int(c.ChannelCount))]; sample['alpha']=float(c.Alpha)
        except: entry['error']=traceback.format_exc()
        return entry
    def valid(entry):
        error=entry.get('source_error',{})
        return (not entry.get('error') and error.get('available') is True and error.get('value') is None and
                len(entry['samples'])==2 and all(x.get('count')==1 for x in entry['samples']))
    def fingerprint(entry):
        return [(x.get('paths'),x.get('space'),x.get('channels'),x.get('alpha')) for x in entry['samples']]
    for label,value in (('file_positive',System.Uri(path).AbsoluteUri),('malformed_negative','data:image/png;base64,not-valid-base64!'),('data_before_save',uri)):
        old,new=create_document(); target,source=graph(new)
        target.BoundaryX=ImageSamplerObject.BoundaryBehaviour.Wrap; target.BoundaryY=ImageSamplerObject.BoundaryBehaviour.Wrap
        target.FilterType=getattr(ImageSamplerObject.ImageFilter,'None'); target.Output=ImageSamplerObject.SampleOutput.LinearRGB
        target.ImageUri=value; result[label]=capture(new,target,source,label)
        if label=='file_positive':
            if not valid(result[label]): raise Exception('fresh file positive control failed')
            if fingerprint(result[label])[0]==fingerprint(result[label])[1]: raise Exception('file control did not distinguish fixture pixels')
        if label=='data_before_save':
            target_id=str(target.InstanceId); ghz=os.path.join(root,'data-uri-sampler.ghz'); result['save_attempt']='started'
            if not DocumentIO(new,False,False,True,False).SaveCopy(ghz,FileContents.Small,getattr(BackupMethod,'None'),None): raise Exception('save failed')
            result['save_attempt']='completed'
        new.Close(); new=None; old.Dispose(); old=None
    System.IO.File.Delete(path); result['fixture_file_removed']=not System.IO.File.Exists(path)
    prior=list(Document.AllDocuments); loader=Document.NewInertDocument()
    if not DocumentIO(loader,False,False,True,False).Open(ghz,System.Array[Document]([]),None): raise Exception('reopen failed')
    found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in prior)
           and d.File is not None and str(d.File.Path)==ghz]
    if len(found)!=1: raise Exception('reopened document ambiguous')
    reopened=found[0]; target,source=graph(reopened,target_id)
    result['reopened_uri_exact']=str(target.ImageUri)==uri
    result['data_after_reopen']=capture(reopened,target,source,'data_after_reopen')
    positive=result['file_positive']; negative=result['malformed_negative']; before=result['data_before_save']; after=result['data_after_reopen']
    result['negative_rejection_observed']=bool(negative.get('error') or (negative.get('source_error',{}).get('available') and negative['source_error'].get('value') is not None) or
                                               (len(negative['samples'])==2 and any(x.get('count')==0 for x in negative['samples'])))
    result['data_matches_file_before']=valid(before) and fingerprint(before)==fingerprint(positive)
    result['data_matches_file_after']=valid(after) and fingerprint(after)==fingerprint(positive)
    result['data_verified_for_sample']=bool(result['negative_rejection_observed'] and result['fixture_file_removed'] and
        result['reopened_uri_exact'] and result['data_matches_file_before'] and result['data_matches_file_after'])
    result['status']='observed'
    result['limitations']=['Native GH2 sampling only; no GH1 semantics or automatic migration hook tested.',
                           'Two sample pixels only; source.Error is private host metadata.']
except: result['reason']=traceback.format_exc()
finally:
    try:
        if reopened is not None: reopened.Close()
        if loader is not None: loader.Close()
        if new is not None: new.Close()
        if old is not None: old.Dispose()
    except: result['cleanup_error']=traceback.format_exc(); result['status']='blocked'
    System.IO.File.WriteAllText(os.path.join(root,'sampler-data-uri-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
