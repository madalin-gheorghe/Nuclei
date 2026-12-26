"""Freeze approved saved sources before preview/view-only revisions."""
import hashlib,json,shutil
from pathlib import Path
repo=Path(__file__).resolve().parents[2]
e=repo/'development/gh2-validation/scratch/approved-presentation-20261203';e.mkdir(exist_ok=True)
dest=repo/'development/gh2-layouts/scratch/Approved_Definitions';dest.mkdir(exist_ok=True)
sources=[
 ('01_Slime Intro','Slime_Intro_Layout_Review/01_Slime Intro.Yellow.ghz'),
 ('02_Minimizing Transport Networks Simple','02_Transport_Networks_Layout_Review/02_Minimizing Transport Networks Simple.Compact.ghz'),
 ('03_Minimizing Transport Networks Complex','03_Transport_Networks_Complex_Layout_Review/03_Minimizing Transport Networks Complex.ghz'),
 ('04_Growth 1','04_Growth_1_Layout_Review/04_Growth 1.ghz'),
 ('05_Growth 2','05_Growth_2_Layout_Review/05_Growth 2.ghz'),
 ('06_Multiple Populations','06_Multiple_Populations_Layout_Review/06_Multiple Populations.ghz')]
cases=[]
for name,path in sources:
    source=repo/'development/gh2-layouts/scratch'/path;baseline=e/(name[:2]+'-before.ghz')
    shutil.copyfile(source,baseline)
    cases.append({'name':name,'source':str(source),'baseline':str(baseline),'destination':str(dest/(name+'.ghz')),
                  'sha256':hashlib.sha256(source.read_bytes()).hexdigest()})
protected={}
for directory in (repo/'examples/v4',repo/'development/gh2-layouts/scratch',repo/'src/v4/Nuclei4.GH2/Examples'):
    for path in directory.rglob('*'):
        if not path.is_file() or dest in path.parents or path==repo/'development/gh2-layouts/scratch/LAYOUT_REVIEW_INDEX.md':continue
        protected[str(path.relative_to(repo))]=hashlib.sha256(path.read_bytes()).hexdigest()
(e/'cases.json').write_text(json.dumps(cases,indent=2))
(e/'protected-hashes.json').write_text(json.dumps(protected,indent=2))
print('Frozen',len(cases),'approved definitions;',len(protected),'protected paths')
