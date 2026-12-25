"""Independent double-precision Gray–Scott predictions and full-field comparison."""

import argparse
import hashlib
import re
from collections import deque
from datetime import datetime
import json
import math
from pathlib import Path


def step(a, b, nx, ny, periodic=False, da=.16, db=.08, feed=.04, kill=.06):
    next_a, next_b = [], []
    for x in range(nx):
        for y in range(ny):
            neighbors = []
            for dx, dy in ((-1, 0), (1, 0), (0, -1), (0, 1)):
                col, row = x + dx, y + dy
                if periodic:
                    col, row = col % nx, row % ny
                elif not (0 <= col < nx and 0 <= row < ny):
                    col, row = x, y
                neighbors.append(col * ny + row)
            center = x * ny + y
            u, v = a[center], b[center]
            lap_a = sum(a[i] - u for i in neighbors)
            lap_b = sum(b[i] - v for i in neighbors)
            uvv = u * v * v
            next_a.append(min(1., max(0., u + da * lap_a - uvv + feed * (1. - u))))
            next_b.append(min(1., max(0., v + db * lap_b + uvv - (feed + kill) * v)))
    return next_a, next_b


def predict(name, nx, ny, ticks, periodic):
    minimum = {"asymmetric": (8, 10), "diffusion": (9, 5)}.get(name, (1, 1))
    if nx < minimum[0] or ny < minimum[1] or ticks < 0:
        raise ValueError(f"{name} requires a grid of at least {minimum} and nonnegative ticks")
    a, b = [1.] * (nx * ny), [0.] * (nx * ny)
    if name == "uniform-seed":
        a, b = [.5] * (nx * ny), [.25] * (nx * ny)
    elif name == "asymmetric":
        for x, y in ((0, 2), (nx - 1, ny - 1), (3, 8), (4, 8), (4, 9), (7, 3)):
            a[x * ny + y], b[x * ny + y] = .5, .25
    elif name == "diffusion":
        for y in range(2, 5):
            for x in range(5, 9):
                a[x * ny + y] = .5
    elif name != "uniform-base":
        points = {
            "interior": (nx // 2, ny // 2),
            "x-seam": (0, ny // 2),
            "y-seam": (nx // 2, 0),
            "corner": (0, 0),
        }
        col, row = points[name]
        a[col * ny + row], b[col * ny + row] = .5, .25

    frames = [{"tick": 0, "A": a, "B": b}]
    for index in range(ticks):
        if name == "diffusion":
            a, b = step(a, b, nx, ny, periodic, feed=0., kill=0.)
        else:
            a, b = step(a, b, nx, ny, periodic)
        frames.append({"tick": index + 1, "A": a, "B": b})
    return frames


def compare(frames, measured):
    if len(measured) != len(frames):
        raise ValueError(f"Expected {len(frames)} frames, received {len(measured)}")
    worst = {"error": 0., "tick": None, "index": None, "channel": None}
    for frame in frames:
        tick = frame["tick"]
        actual = measured[tick]
        if type(actual["tick"]) is not int or tick != actual["tick"]:
            raise ValueError(f"Expected tick {tick}, received {actual['tick']}")
        tolerance = 1e-5 if tick <= 1 else 1e-4
        for channel in ("A", "B"):
            values = actual[channel]
            expected = frame[channel]
            if len(values) != len(expected):
                raise ValueError(f"Wrong length for tick {tick} channel {channel}")
            for index, (candidate, oracle) in enumerate(zip(values, expected)):
                if type(candidate) not in (int, float) or not math.isfinite(candidate) or not 0. <= candidate <= 1.:
                    raise ValueError(f"Invalid value {candidate} at tick {tick} {channel}[{index}]")
                error = abs(candidate - oracle)
                if error > tolerance:
                    raise ValueError(f"First mismatch at tick {tick} {channel}[{index}]: "
                                     f"measured {candidate}, predicted {oracle}, error {error}")
                if error > worst["error"]:
                    worst = {"error": error, "tick": tick, "index": index, "channel": channel}
    return worst


def self_check():
    if not __debug__:
        raise RuntimeError("Enable Python assertions for the historical numerical checks.")
    cases = (
        ("uniform-base", False, 298, 1., 0.),
        ("uniform-seed", False, 298, .48875, .25625),
        ("interior", False, 149, .80875, .17625),
        ("interior", False, 136, .92, .02),
        ("interior", False, 135, 1., 0.),
        ("x-seam", True, 292, .92, .02),
        ("x-seam", False, 292, 1., 0.),
        ("y-seam", True, 155, .92, .02),
        ("corner", True, 286, .92, .02),
    )
    for name, periodic, cell, a, b in cases:
        frame = predict(name, 23, 13, 1, periodic)[-1]
        assert math.isclose(frame["A"][cell], a, abs_tol=1e-13)
        assert math.isclose(frame["B"][cell], b, abs_tol=1e-13)
    for periodic in (False, True):
        frames = predict("diffusion", 23, 13, 20, periodic)
        initial = math.fsum(frames[0]["A"])
        assert all(abs(math.fsum(f["A"]) - initial) / initial <= 1e-5 for f in frames)



def validate(frames, measured, diffusion=False):
    result = compare(frames, measured)
    if diffusion:
        start = math.fsum(measured[0]["A"])
        drift = max(abs(math.fsum(frame["A"]) - start) / start for frame in measured)
        if drift > 1e-5:
            raise ValueError(f"Diffusion-only GPU mass drift {drift} exceeds 1e-5")
        result["relativeMassDrift"] = drift
    return result


def scenarios():
    """GH1 rd_numeric.run_numeric emits exactly this set of 13 captures."""
    for name in ("uniform-base", "uniform-seed", "interior", "asymmetric"):
        yield name, 23, 13, 20 if name == "asymmetric" else 1, False
    yield "asymmetric", 128, 128, 20, False
    for name in ("x-seam", "y-seam", "corner", "diffusion"):
        for periodic in (False, True):
            yield name, 23, 13, 20 if name == "diffusion" else 1, periodic


def suite(root, report=None):
    cases = {}
    for name, nx, ny, steps, periodic in scenarios():
        key = f"{name}-{nx}x{ny}-{'periodic' if periodic else 'closed'}.json"
        cases[key] = (name, nx, ny, steps, periodic)
    actual = {p.name for p in root.glob("*.json")
              if re.fullmatch(r".+-\d+x\d+-(closed|periodic)", p.stem)}
    if actual != cases.keys():
        raise ValueError(f"Missing {sorted(cases.keys()-actual)}, unexpected {sorted(actual-cases.keys())}")
    rows = {}
    for key, spec in cases.items():
        name, nx, ny, steps, _ = spec
        samples = json.loads((root / key).read_bytes())
        row = validate(predict(*spec), samples, name == "diffusion")
        row.update(steps=steps, cells=nx * ny)
        rows[key] = row
    with (report or root / "independent-oracle-comparisons.json").open("x", encoding="utf-8") as out:
        out.write(json.dumps(rows, indent=2, allow_nan=False) + "\n")
    return rows


# Preserve the expansion harness operation order, different seed positions,
# and separate reference equations. Only this profile needs NumPy.
def state(nx,ny):
    return [[(.5,.25) if (x,y) in [(0,2),(3,8),(3,9),(4,9),(nx-1,ny-1)] else (1.,0.) for y in range(ny)] for x in range(nx)]
def solve(old,da=.16,db=.08,f=.04,k=.06,dt=1,periodic=False):
    xx,yy=len(old),len(old[0])
    nxt=[]
    for x,col in enumerate(old):
        row=[]
        for y,(a,b) in enumerate(col):
            da_sum=db_sum=0.
            for u,v in ((x+1,y),(x-1,y),(x,y-1),(x,y+1)):
                if not periodic and (u<0 or v<0 or u>=xx or v>=yy):continue
                an,bn=old[u%xx][v%yy]
                da_sum+=an-a
                db_sum+=bn-b
            feed=f[x][y] if isinstance(f,list) else f
            kill=k[x][y] if isinstance(k,list) else k
            rate=a*b*b
            av=a+dt*(da*da_sum-rate+feed*(1-a))
            bv=b+dt*(db*db_sum+rate-(feed+kill)*b)
            if not math.isfinite(av+bv):raise ValueError((x,y,av,bv))
            row.append((min(1,max(0,av)),min(1,max(0,bv))))
        nxt.append(row)
    return nxt

def components(mask):
    seen=set()
    sizes=[]
    holes=0
    xx,yy=mask.shape
    for px,py in zip(*mask.nonzero()):
        p=int(px),int(py)
        if p in seen:continue
        queue=deque([p]);seen.add(p)
        edge=False;count=0
        while queue:
            x,y=queue.popleft()
            count+=1
            if x==0 or y==0 or x==xx-1 or y==yy-1:edge=True
            for u,v in ((x-1,y),(x+1,y),(x,y-1),(x,y+1)):
                if 0<=u<xx and 0<=v<yy and (u,v) not in seen and mask[u,v]:
                    seen.add((u,v))
                    queue.append((u,v))
        if not edge:holes+=1
        sizes.append(count)
    return sizes,holes

# Vectorized only for 3 x 2,000 update reference. Closed exterior via one contribution per internal face.
def lap(a):
    import numpy as np
    d=np.zeros_like(a)
    for n in (0,1):
        m=a if n==0 else a.T
        out=d if n==0 else d.T
        jump=m[1:,:]-m[:-1,:]
        out[:-1,:]+=jump
        out[1:,:]-=jump
    return d

def patterns(out):
    import numpy as np
    x,y=np.indices((128,128))+.5
    mask=np.zeros(x.shape,bool)
    centers=[(22,29),(30,92),(64,64),(91,40),(100,99)]
    for u,v in centers:mask|=(x-u)**2+(y-v)**2<=36
    results={}
    for name,f,k in [('Spots',.025,.060),('Stripes',.037,.060),('Branching',.038,.059)]:
        a=np.where(mask,.5,1.);b=np.where(mask,.25,0.)
        for t in range(1,2001):
            flux=a*b*b
            na=a+.16*lap(a)-flux+f*(1-a)
            nb=b+.08*lap(b)+flux-(f+k)*b
            if not (np.isfinite(na).all() and np.isfinite(nb).all()):raise ValueError((name,t))
            a=np.clip(na,0,1);b=np.clip(nb,0,1)
            if t in (1,20,2000):np.stack((a,b)).astype('<f8').tofile(out/(name+'-'+str(t)+'.f64'))
        sizes,_=components(b>=.2)
        _,holes=components(b<.2)
        results[name]=dict(feed=f,kill=k,n=len(sizes),largest=max(sizes),active=sum(sizes),holes=holes,centers=centers,seed=int(mask.sum()))
    return results

def write_case(folder,name,values):
    import numpy as np
    a=np.asarray(values).transpose(2,0,1).astype('<f8')
    path=folder/(name+'.f64');a.tofile(path)
    return dict(shape=a.shape,sha256=hashlib.sha256(path.read_bytes()).hexdigest().upper(),last=a[:,-1,-1].tolist())

def expansion(folder):
    import numpy as np
    folder.mkdir()
    tests={}
    for nx,ny in [(23,13),(128,128)]:
        a=state(nx,ny)
        tests['initial'+str(nx)]=write_case(folder,'initial'+str(nx),a)
        for t in range(1,21):
            a=solve(a)
            name='step%d-%02d'%(nx,t)
            tests[name]=write_case(folder,name,a)
    a=state(23,13)
    for key,args in [('Da',{'da':.08}),('Db',{'db':.11}),('Feed',{'f':.055}),('Kill',{'k':.065}),('Dt',{'dt':1.3}),('Wrap',{'periodic':True})]:
        tests[key]=write_case(folder,key,solve(a,**args))
    for n in (1,4,10):
        for kind in ('Feed','Kill'):
            p=[[(.5,.27)]*13 for _ in range(23)]
            for _ in range(n):p=solve(p,**({'f':.06} if kind=='Feed' else {'k':.065}))
            name="staged%s%d"%(kind,n)
            tests[name]=write_case(folder,name,p)
    assert np.allclose(tests['step23-01']['last'],[.64875,.21625],atol=1e-12,rtol=0)
    assert np.allclose(tests['stagedFeed4']['last'],[.47285612,.28694287],atol=1e-8,rtol=0)
    assert abs(tests['Da']['last'][0]-tests['step23-01']['last'][0])>.01
    index=dict(scope='Independent CPU expectations only',captured=datetime.now().astimezone().isoformat(),layout='2 x Nx x Ny doubles LE. A plane first.',fixtures=tests,presets=patterns(folder))
    (folder/'expected.json').write_text(json.dumps(index,indent=2))
    print(len(tests),index['presets'])

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--case", default="asymmetric",
                        choices=("uniform-base", "uniform-seed", "asymmetric", "diffusion",
                                 "interior", "x-seam", "y-seam", "corner"))
    parser.add_argument("--nx", type=int, default=23)
    parser.add_argument("--ny", type=int, default=13)
    parser.add_argument("--ticks", type=int, default=20)
    parser.add_argument("--periodic", action="store_true")
    parser.add_argument("--predictions", type=Path)
    parser.add_argument("--compare", type=Path)
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--suite", type=Path, help="Compare the 13 GH1 numeric JSON captures")
    group.add_argument("--expansion", type=Path, help="Generate the spatial reference in a new directory (NumPy)")
    parser.add_argument("--new-report", type=Path, help="New suite report file")
    args = parser.parse_args()
    if args.new_report and not args.suite:
        parser.error("--new-report requires --suite")
    if args.suite or args.expansion:
        if (args.compare or args.predictions or args.periodic or
                (args.case, args.nx, args.ny, args.ticks) != ("asymmetric", 23, 13, 20)):
            parser.error("Choose either a single case or a complete profile")
        self_check()
        if args.suite:
            suite(args.suite, args.new_report)
        else:
            expansion(args.expansion)
        return
    if args.compare and args.predictions:
        parser.error("Generate predictions separately from comparing the measured data")
    self_check()
    frames = predict(args.case, args.nx, args.ny, args.ticks, args.periodic)
    if args.predictions:
        with args.predictions.open("x", encoding="utf-8") as out:
            out.write(json.dumps(frames, allow_nan=False))
    if args.compare:
        measured = json.loads(args.compare.read_text(encoding="utf-8-sig"))
        observed = validate(frames, measured, args.case == "diffusion")
        print(json.dumps(observed, allow_nan=False))
    else:
        print(f"Oracle self-check passed. Computed {len(frames)} frames.")


if __name__ == "__main__":
    main()
