"""Prepare review copies from the approved examples without a Rhino process."""
import json
import re
import subprocess
from pathlib import Path

repo=Path(__file__).resolve().parents[2]
out=repo/'development/gh2-layouts/scratch'/'Slider_Alignment_02_06'
out.mkdir(parents=True,exist_ok=True)
tool=repo/'tools'/'DefinitionLayout'
def powershell(script,*args):
    result=subprocess.run(['pwsh','-NoProfile','-File',str(script),*map(str,args)],
                          text=True,capture_output=True,check=True)
    return result.stdout.strip()

jobs=[]
for number in range(2,7):
    gh1=next((repo/'examples'/'v4').glob(f'{number:02}_*.gh'))
    gh2=repo/'development/gh2-layouts/scratch'/'Approved_Definitions'/(gh1.stem+'.ghz')
    if not gh2.is_file():
        raise FileNotFoundError(gh2)
    gh2_sliders=json.loads(powershell(tool/'Get-ArchiveSliders.ps1','-Path',gh2))
    gh2_labels={s['name']:s['width']-s['hostingWidth'] for s in gh2_sliders}
    for source,sliders in ((gh1,json.loads(powershell(tool/'Get-ArchiveSliders.ps1','-Path',gh1))),
                           (gh2,gh2_sliders)):
        if isinstance(sliders,dict):
            sliders=[sliders]
        edits=[]
        for s in sliders:
            label=s['width']-s['hostingWidth'] if 'hostingWidth' in s else gh2_labels.get(s['name'],max(62,len(s['name'])*7+20))
            width=round(label+179,2)
            edits.append(dict(id=s['id'],x=round(s['x']+s['width']-width,2),
                              y=s['y'],width=width,**({'hostingWidth':179} if 'hostingWidth' in s else {})))
        folder=out/f'{number:02}_{source.stem[3:]}'/('GH1' if source.suffix=='.gh' else 'GH2')
        folder.mkdir(parents=True,exist_ok=True)
        manifest=folder/'layout.json'
        manifest.write_text(json.dumps(edits,indent=2),encoding='utf-8')
        review=folder/source.name
        powershell(tool/'Edit-SliderLayout.ps1','-Path',source,'-LayoutPath',manifest,'-OutputPath',review)
        jobs.append(dict(name=source.name,source=str(source),review=str(review),sliders=len(edits)))
        print(f'{source.name}: {len(edits)} sliders')
(out/'batch.json').write_text(json.dumps(jobs,indent=2),encoding='utf-8')
