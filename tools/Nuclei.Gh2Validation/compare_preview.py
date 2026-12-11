"""Compare isolated fixed-frame captures; this is one viewport sample, not the viewport gate."""
import json
import sys
from pathlib import Path
from PIL import Image, ImageChops
from compare import load, compare

root = Path(sys.argv[1])
result = {"status": "blocked", "scope": "tiny frame 10 particle, density and trail captures"}
try:
    frames = [load(root / f"{host}-preview-frame.json") for host in ("gh1", "gh2")]
    if any(frame["iteration"] != 10 for frame in frames):
        raise ValueError("expected preview at iteration 10")
    if any(frames[0][key] != frames[1][key] for key in ("dimensions", "active_mask", "particle_count")):
        raise ValueError("preview fixture configuration differs")
    state = compare(*frames)
    result["frame_comparison"] = state
    images = {}
    for host in ("gh1", "gh2"):
        for kind in ("baseline", "particles", "density", "trail", "trail-density"):
            images[host, kind] = Image.open(root / f"{host}-preview-{kind}.png").convert("RGB")
            if images[host, kind].size != (800, 800):
                raise ValueError("unexpected capture size")
    differences = {}
    for host in ("gh1", "gh2"):
        for kind in ("particles", "density", "trail", "trail-density"):
            bbox = ImageChops.difference(images[host, "baseline"], images[host, kind]).getbbox()
            differences[f"{host}_{kind}_visible_bbox"] = bbox
            if bbox is None:
                raise ValueError(f"{host} {kind} capture is blank")
    for kind in ("baseline", "particles", "density", "trail", "trail-density"):
        differences[f"paired_{kind}_difference_bbox"] = ImageChops.difference(images["gh1", kind], images["gh2", kind]).getbbox()
    result["images"] = differences
    for host, log in (("gh1", "gh1-preview.log"), ("gh2", "preview-sample.log")):
        if "TRAIL_SAMPLES=5" not in (root / log).read_text(encoding="utf-8-sig"):
            raise ValueError(f"{host} trail sample count not established")
    # Trails contain history which can diverge even with identical final positions.
    paired_kinds = ["baseline"]
    if state["status"] == "pass":
        paired_kinds.extend(["particles", "density"])
    result["paired_pixel_gates"] = paired_kinds
    result["status"] = "mismatch" if any(differences[f"paired_{k}_difference_bbox"] for k in paired_kinds) else "pass"
except Exception as exc:
    result["reason"] = str(exc)
print(json.dumps(result, sort_keys=True))
