"""Correct two host-displaced 07 toggles in a separate review copy."""
import os, json, traceback, clr, System
root=os.environ['NUCLEI_SAMPLER_GHIO_ROOT']; result={'status':'blocked','scope':'07 two displaced toggles layout correction'}
loader=doc=second_loader=reopened=None
def progress(s): System.IO.File.WriteAllText(os.path.join(root,'progress.txt'),s)
try:
    clr.AddReference('Grasshopper2')
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod
    from Grasshopper2.Parameters import IParameter
    parameter_type=clr.GetClrType(IParameter)
    def wiring(d):
        return {str(o.InstanceId):[str(x) for x in o.Inputs] for o in d.Objects.PrimaryAndSecondary if parameter_type.IsInstanceOfType(o) and len(list(o.Inputs))}
    def identities(d): return sorted([str(o.InstanceId)+'|'+str(o.GetType().FullName) for o in d.Objects.PrimaryAndSecondary])
    def open_path(path):
        before=list(Document.AllDocuments); loader=Document.NewInertDocument()
        if not DocumentIO(loader,False,False,True,False).Open(path,System.Array[Document]([]),None): raise Exception('open failed')
        found=[d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d,x) for x in before) and d.File is not None and str(d.File.Path)==path]
        if len(found)!=1: raise Exception('open result ambiguous')
        return loader,found[0]
    source=os.path.join(root,'review-input.ghz'); progress('opening review copy'); loader,doc=open_path(source)
    original_wiring=wiring(doc); original_ids=identities(doc)
    items=list(doc.Objects.PrimaryAndSecondary); result['moves']=[]
    for (x,y),(nx,ny) in (((4368,1148),(2043,564)),((8696,2748),(4113,1364))):
        hits=[o for o in items if str(o.GetType().FullName)=='Grasshopper2.Parameters.Special.ToggleObject' and o.Attributes is not None and abs(float(o.Attributes.Pivot.X)-x)<2 and abs(float(o.Attributes.Pivot.Y)-y)<2]
        if len(hits)!=1: raise Exception('displaced toggle absent or ambiguous at {},{}'.format(x,y))
        target=hits[0]; old=target.Attributes.Pivot
        target.Attributes.Move(System.Single(nx-float(old.X)),System.Single(ny-float(old.Y)))
        p=target.Attributes.Pivot
        if abs(float(p.X)-nx)>1 or abs(float(p.Y)-ny)>1: raise Exception('toggle did not reach target')
        result['moves'].append({'id':str(target.InstanceId),'before':[float(old.X),float(old.Y)],'after':[float(p.X),float(p.Y)]})
    images=[o for o in items if str(o.GetType().FullName)=='Grasshopper2.Parameters.Special.ImageSamplerObject']
    if len(images)!=1: raise Exception('image sampler ambiguous')
    image_path=os.path.join(root,'07-gradient-image.png'); uri=System.Uri(image_path).AbsoluteUri
    images[0].ImageUri=uri
    if wiring(doc)!=original_wiring or identities(doc)!=original_ids: raise Exception('layout changed graph identity or wiring')
    destination=os.path.join(root,'07_Gradient_Map_ORGANIZED_REVIEW.ghz'); progress('saving alternate layout')
    if not DocumentIO(doc,False,False,True,False).SaveCopy(destination,FileContents.Small,getattr(BackupMethod,'None'),None): raise Exception('save failed')
    doc.Close(); doc=None; progress('reopening alternate layout'); second_loader,reopened=open_path(destination)
    if wiring(reopened)!=original_wiring or identities(reopened)!=original_ids: raise Exception('reopened graph identity or wiring changed')
    for move in result['moves']:
        hits=[o for o in reopened.Objects.PrimaryAndSecondary if str(o.InstanceId)==move['id']]
        if len(hits)!=1 or abs(float(hits[0].Attributes.Pivot.X)-move['after'][0])>1 or abs(float(hits[0].Attributes.Pivot.Y)-move['after'][1])>1: raise Exception('reopened toggle position differs')
    images=[o for o in reopened.Objects.PrimaryAndSecondary if str(o.GetType().FullName)=='Grasshopper2.Parameters.Special.ImageSamplerObject']
    if len(images)!=1 or str(images[0].ImageUri)!=uri: raise Exception('reopened image URI differs')
    result.update({'status':'pass','review_path':destination,'image_path':image_path,'ordered_inputs':len(original_wiring),
        'limitations':['Only two host-displaced toggles restored to GH1 positions; broader organization and visual overlaps need user review.',
                       'Existing groups and other components are unchanged; native image sampling remains approximate.',
                       'Image URI is an absolute local path; keep PNG in this folder.']})
except: result['reason']=traceback.format_exc()
finally:
    try:
        if reopened is not None: reopened.Close()
        if second_loader is not None: second_loader.Close()
        if doc is not None: doc.Close()
        if loader is not None: loader.Close()
    except: result['status']='blocked'; result['cleanup_error']=traceback.format_exc()
    System.IO.File.WriteAllText(os.path.join(root,'gradient-layout-result.json'),json.dumps(result,sort_keys=True,allow_nan=False))
