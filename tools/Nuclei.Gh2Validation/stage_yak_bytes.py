"""Extract a known Yak to a new task-owned directory; this is not installation."""
import hashlib, json, stat, sys, zipfile
from pathlib import Path, PurePosixPath

yak = Path(sys.argv[1]).resolve()
target = Path(sys.argv[2]).resolve()
expected = sys.argv[3].upper()
workspace = Path(__file__).resolve().parents[2]
if target == workspace or workspace not in target.parents:
    raise SystemExit('Extraction target must be a new directory within the workspace')
actual = hashlib.sha256(yak.read_bytes()).hexdigest().upper()
if actual != expected:
    raise SystemExit('Yak SHA256 differs from requested candidate')
if target.exists():
    raise SystemExit('Extraction target exists; refusing to overwrite')
with zipfile.ZipFile(yak) as archive:
    entries = archive.infolist()
    names = [entry.filename for entry in entries if not entry.is_dir()]
    if len(names) != len(set(names)):
        raise SystemExit('Duplicate Yak entry')
    for entry in entries:
        path = PurePosixPath(entry.filename)
        mode = (entry.external_attr >> 16) & 0xFFFF
        if path.is_absolute() or '..' in path.parts or '\\' in entry.filename or ':' in entry.filename or stat.S_ISLNK(mode):
            raise SystemExit('Unsafe Yak entry: ' + entry.filename)
    target.mkdir(parents=True)
    for entry in entries:
        destination = target.joinpath(*PurePosixPath(entry.filename).parts)
        if entry.is_dir():
            destination.mkdir(parents=True, exist_ok=True)
            continue
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination.write_bytes(archive.read(entry))
    files = {name: hashlib.sha256((target / name).read_bytes()).hexdigest().upper() for name in names}
report = {'scope':'task-owned extracted Yak bytes; not an installation', 'yak':str(yak), 'yak_sha256':actual,
          'target':str(target), 'file_sha256':files}
(target.parent / (target.name + '-stage-summary.json')).write_text(json.dumps(report,indent=2,sort_keys=True),encoding='utf-8')
print(json.dumps({'status':'staged','target':str(target),'yak_sha256':actual,'files':len(files)}))
