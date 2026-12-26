"""Read the author's GH1 group palette; revise only the Slime review grouping."""
from GH_IO.Serialization import GH_Archive
from Grasshopper.Kernel import GH_Document
from Grasshopper2.UI import Editor
SolutionServer.EnableSolutions=False
palette=json.loads(System.IO.File.ReadAllText(os.path.join(repo,'development/gh2-validation/scratch','slime-group-colours-20261202','gh1-palette.json')).lstrip(u'\ufeff'))
result['gh1_palette']=[p for p in palette if p['file']=='01_Slime Intro.gh']
yellow_only=result['mode']=='particleyellow'
baseline=os.path.join(repo,'development/gh2-layouts/scratch','Slime_Intro_Layout_Review','01_Slime Intro.Colours.ghz' if yellow_only else '01_Slime Intro.ghz')
doc=reopen(baseline);Editor.Instance.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
groups=[o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='GroupObject']
result['gh2_group_properties']=[str(p.Name)+':'+str(p.PropertyType.FullName)+':'+str(p.CanWrite) for p in groups[0].GetType().GetProperties()]
result['gh2_group_methods']=[str(m) for m in groups[0].GetType().GetMethods() if any(k in str(m.Name).lower() for k in ('color','colour','content'))]
if result['mode'] in ('groupcolours','particleyellow'):
    from Grasshopper2.SpecialObjects import GroupObject
    from Grasshopper2.Eto.Drawing import OpenColor
    from Eto.Drawing import RectangleF
    result['native_colour_families']=[str(n) for n in System.Enum.GetNames(clr.GetClrType(OpenColor.Family))]
    mapping={'ae21cb71-4ef7-4dc8-92d5-824924f0e84a':'Violet',
             '3bae5dbb-96f0-467b-a9e9-54b0570a9d95':'Violet',
             '49766eba-ef57-4aa4-8ea5-39548e950e29':'Lime',
             '6dea013e-a65f-4f55-8c02-b33842d463fa':'Lime'}
    if yellow_only:mapping={'49766eba-ef57-4aa4-8ea5-39548e950e29':'Yellow','6dea013e-a65f-4f55-8c02-b33842d463fa':'Yellow'}
    result['group_colour_changes']=[]
    for group in groups:
        if str(group.InstanceId) not in mapping:continue
        family=mapping[str(group.InstanceId)]
        result['group_colour_changes'].append({'id':str(group.InstanceId),'name':unicode(group.UserName),'before':str(group.GroupColour),'after':family,'members':[str(i) for i in group.ContentIds]})
        group.GroupColour=System.Enum.Parse(clr.GetClrType(OpenColor.Family),family)
    preview_ids=['f77cab39-72cc-4b73-aaba-53da0bdc77d2','3c18483f-1d61-4c54-8039-ef81af39a53f']
    if yellow_only:preview=next(g for g in groups if str(g.UserName)=='Preview')
    else:
        preview=GroupObject();preview.UserName='Preview'
        preview.GroupColour=System.Enum.Parse(clr.GetClrType(OpenColor.Family),'Teal')
        doc.Objects.Add(preview,PointF(1700,140))
        for oid in preview_ids:
            if not preview.AddContent(System.Guid(oid)):raise Exception('Preview membership failed')
    result['preview_group']={'id':str(preview.InstanceId),'name':'Preview','family':'Teal','members':preview_ids}
    destination=os.path.join(repo,'development/gh2-layouts/scratch','Slime_Intro_Layout_Review','01_Slime Intro.Yellow.ghz' if yellow_only else '01_Slime Intro.Colours.ghz')
    # Render before saving so group bounds and the thumbnail use the new colours.
    def capture(prefix):
        Editor.Instance.Documents.Push(doc,None);Rhino.RhinoApp.Wait()
        for label,region,w,h in [('overview',RectangleF(20,0,1780,730),1780,730),('settings',RectangleF(540,125,600,570),900,855),('preview',RectangleF(1170,20,600,285),1200,570)]:
            bitmap=Editor.Instance.Canvas.DrawToBitmap(region,w,h,True,True,True)
            bitmap.Save(os.path.join(root,prefix+'-'+label+'.png'),ImageFormat.Png);bitmap.Dispose()
    capture('before-save')
    if not DocumentIO(doc,False,False,True,False).SaveCopy(destination,FileContents.All,getattr(BackupMethod,'None'),None):raise Exception('Colour review save failed')
    doc.Close()
    from System.IO.Compression import ZipFile,ZipArchiveMode
    source_zip=ZipFile.OpenRead(baseline);target_zip=ZipFile.Open(destination,ZipArchiveMode.Update)
    try:
        for entry in source_zip.Entries:
            if entry.FullName in ('Document.root','Requirements.root','canvas.png','version'):continue
            old_entry=target_zip.GetEntry(entry.FullName)
            if old_entry is not None:old_entry.Delete()
            new_entry=target_zip.CreateEntry(entry.FullName)
            source_stream=entry.Open();target_stream=new_entry.Open()
            try:source_stream.CopyTo(target_stream)
            finally:source_stream.Dispose();target_stream.Dispose()
    finally:source_zip.Dispose();target_zip.Dispose()
    doc=reopen(destination)
    reopened_groups={str(o.InstanceId):o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name=='GroupObject'}
    for oid,family in mapping.items():
        if str(reopened_groups[oid].GroupColour)!=family:raise Exception('Group colour did not persist')
    p=reopened_groups[result['preview_group']['id']]
    if sorted(str(i) for i in p.ContentIds)!=sorted(preview_ids):raise Exception('Preview membership changed')
    if str(p.GroupColour)!='Teal':raise Exception('Preview colour changed')
    capture('review')
    result['colour_review_path']=destination
doc.Close()
