# coding: utf-8
"""Convert staged GH1 definitions to editable GH2 candidate files."""
import json
import os
import traceback
import System
import clr
clr.AddReference('GH_IO')
clr.AddReference('Grasshopper')
clr.AddReference('Grasshopper2')
from System.Reflection import BindingFlags
from GH_IO.Serialization import GH_Archive
from Grasshopper.Kernel import GH_Document
from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, SolutionServer
from Grasshopper2.Doc.Migration import MigrationLevel
from Grasshopper2.Interop import IGH_Document

stage = os.environ['NUCLEI_MISSING_CONVERSION_STAGE']
root = os.environ['NUCLEI_INTERFACE_ROOT']
names = sorted(os.path.splitext(name)[0] for name in os.listdir(os.path.join(stage, 'GH1'))
               if name.lower().endswith('.gh'))
if not names:
    raise ValueError('No staged GH1 definitions')
result = {'status':'blocked', 'files':[]}
GH_Document.EnableSolutions = False
SolutionServer.EnableSolutions = False
convert = clr.GetClrType(DocumentIO).GetMethod('Convert1',BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)
if convert is None:
    raise Exception('GH2 Convert1 API unavailable')

for name in names:
    source = os.path.join(stage,'GH1',name+'.gh')
    output = os.path.join(stage,'GH2',name+'.converted.ghz')
    row = {'name':name,'source':source,'output':output}
    try:
        old = GH_Document()
        old.Enabled = False
        archive = GH_Archive()
        if not archive.ReadFromFile(source) or not archive.ExtractObject(old,'Definition'):
            raise Exception('GH1 source could not be restored')
        row['gh1_objects'] = len(list(old.Objects))
        row['gh1_archive_messages'] = [str(x.Message) if hasattr(x,'Message') else str(x) for x in archive.Messages]
        new = convert.Invoke(None,System.Array[object]([IGH_Document(old),MigrationLevel.Total]))
        if new is None:
            raise Exception('GH2 conversion returned no document')
        row['gh2_objects'] = len(list(new.Objects.PrimaryAndSecondary))
        row['gh2_types'] = sorted(set(str(x.GetType().FullName) for x in new.Objects.PrimaryAndSecondary))
        row['placeholders'] = [str(x.GetType().FullName) for x in new.Objects.PrimaryAndSecondary
                               if 'placeholder' in str(x.GetType().Name).lower()]
        if not DocumentIO(new,False,False,True,False).SaveCopy(output,FileContents.All,getattr(BackupMethod,'None'),None):
            raise Exception('GH2 save failed')
        row['status']='converted'
    except Exception:
        row['status']='error'
        row['error']=traceback.format_exc()
    finally:
        result['files'].append(row)
        try: old.Dispose()
        except: pass
        try: new.Close()
        except: pass

result['status'] = 'pass' if all(x['status']=='converted' for x in result['files']) else 'blocked'
System.IO.File.WriteAllText(os.path.join(root,'result.json'),json.dumps(result,indent=2))
