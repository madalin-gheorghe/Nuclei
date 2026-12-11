"""Start an idle-driven continuous-Run trace in task-owned Rhino documents."""
import clr
import os
import System
import time
import traceback
import scriptcontext
from System.Reflection import BindingFlags

import Rhino
clr.AddReference("Grasshopper2")
from Grasshopper2.Doc import Document, DocumentIO, SolutionMode
from System.Threading import CancellationTokenSource

root = System.Environment.GetEnvironmentVariable("NUCLEI_LIFECYCLE_RUN_ROOT")
result = os.path.join(root, "run-trace.log")
archive = os.path.join(root, "lifecycle-working-copy.ghz")
flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public
state = {"docs": [], "loaders": [], "counts": {"started": 0, "completed": 0, "cancelled": 0, "faulted": 0, "draws": 0},
         "captures": 0, "deadline": time.time() + 35, "closed_at": None, "reset_during_run": False, "errors": []}


def open_case():
    before = list(Document.AllDocuments)
    loader = Document.NewInertDocument(); state["loaders"].append(loader)
    if not DocumentIO(loader, False, False, True, False).Open(archive, System.Array[Document]([]), None):
        raise Exception("failed to reopen task archive")
    fresh = [d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d, x) for x in before)
             and d.File is not None and str(d.File.Path) == archive]
    if len(fresh) != 1:
        raise Exception("cannot uniquely identify reopened task document")
    doc = fresh[0]; state["docs"].append(doc)
    solver = next(o for o in doc.Objects.PrimaryAndSecondary if o.GetType().Name == "SolverGpu")
    return doc, solver, list(solver.Parameters.Inputs)


def set_bool(parameter, value):
    parameter.Set(System.Array[System.Boolean]([value])); parameter.Expire()


def iteration(solver):
    return int(solver.GetType().GetField("iteration", flags).GetValue(solver))


def finish(status, detail):
    try:
        Rhino.RhinoApp.Idle -= idle
        Rhino.Display.DisplayPipeline.DrawForeground -= draw
        a = state.get("a")
        if a is not None and a in state["docs"]:
            a.Solution.SolutionStarted -= started
            a.Solution.SolutionCompleted -= completed
            a.Solution.SolutionCancelled -= cancelled
            a.Solution.SolutionFaulted -= faulted
        for doc in list(state["docs"]):
            doc.Close()
        for loader in state["loaders"]:
            loader.Close()
    except:
        state["errors"].append("cleanup: " + traceback.format_exc())
        status = "blocked"
    lines = ["STATUS=" + status, "DETAIL=" + detail,
             "COUNTS=" + str(state["counts"]), "CAPTURES=" + str(state["captures"]),
             "RESET_DURING_RUN=" + str(state["reset_during_run"])] + state["errors"]
    if status == "pass": lines.append("GH2_RUN_TRACE=PASS")
    System.IO.File.WriteAllLines(result, System.Array[System.String](lines))
    scriptcontext.sticky.pop("nuclei_gh2_run_trace", None)


def started(sender, event): state["counts"]["started"] += 1
def completed(sender, event): state["counts"]["completed"] += 1
def cancelled(sender, event): state["counts"]["cancelled"] += 1
def faulted(sender, event): state["counts"]["faulted"] += 1
def draw(sender, event): state["counts"]["draws"] += 1


def idle(sender, event):
    try:
        if time.time() > state["deadline"]:
            finish("blocked", "idle trace timed out"); return
        if state["closed_at"] is not None:
            if time.time() - state["closed_at"] < 0.5: return
            if iteration(state["sb"]) != state["b_before"]:
                finish("fail", "other document advanced after Run document closed"); return
            if state["sa"].GetType().GetField("engine", flags).GetValue(state["sa"]) is not None:
                finish("fail", "closed Run document retained its engine"); return
            for name in ("pendingContinuation", "continuationDocument"):
                if state["sa"].GetType().GetField(name, flags).GetValue(state["sa"]) is not None:
                    finish("fail", "closed Run document retained " + name); return
            finish("pass", "other document stayed idle and closed engine was disposed"); return
        current = iteration(state["sa"])
        if state["captures"] < 4 and current >= (state["captures"] + 1) * 3:
            bitmap = Rhino.RhinoDoc.ActiveDoc.Views.ActiveView.CaptureToBitmap()
            if bitmap is not None:
                if state["captures"] == 0:
                    bitmap.Save(os.path.join(root, "run-draw-sample.png"), System.Drawing.Imaging.ImageFormat.Png)
                bitmap.Dispose(); state["captures"] += 1
        if current >= 10 and not state["reset_during_run"]:
            set_bool(state["ia"][4], True)
            state["sa"].Expire()
            reset = state["a"].Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
            if str(reset.Phase) != "Completed" or iteration(state["sa"]) != 0:
                finish("fail", "reset during continuous Run did not complete at zero"); return
            set_bool(state["ia"][4], False)
            state["reset_during_run"] = True
            return
        if current < 20: return
        c = state["counts"]
        if c["completed"] < 10 or c["faulted"] != 0:
            finish("fail", "continuous Run did not complete enough fault-free solutions"); return
        if c["draws"] == 0:
            finish("blocked", "no offscreen viewport draw callback observed"); return
        state["b_before"] = iteration(state["sb"])
        set_bool(state["ia"][2], False)
        a = state["a"]
        a.Solution.SolutionStarted -= started; a.Solution.SolutionCompleted -= completed
        a.Solution.SolutionCancelled -= cancelled; a.Solution.SolutionFaulted -= faulted
        a.Close(); state["docs"].remove(a)
        state["closed_at"] = time.time()
    except:
        state["errors"].append(traceback.format_exc())
        finish("blocked", "idle trace raised an exception")


try:
    lifecycle_log = os.path.join(root, "lifecycle.log")
    if not os.path.isfile(lifecycle_log) or "GH2_LIFECYCLE_BOUNDED=PASS" not in open(lifecycle_log).read():
        raise Exception("bounded lifecycle prerequisite did not pass")
    a, sa, ia = open_case(); b, sb, ib = open_case()
    state.update({"a": a, "sa": sa, "ia": ia, "sb": sb})
    for doc, solver, inputs in ((a, sa, ia), (b, sb, ib)):
        set_bool(inputs[2], False); set_bool(inputs[3], False); set_bool(inputs[4], True)
        solver.Expire()
        solution = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(solution.Phase) != "Completed" or iteration(solver) != 0:
            raise Exception("reset did not complete")
        set_bool(inputs[4], False)
    ia[5].Set(System.Array[System.Int32]([30])); ia[5].Expire()
    a.Solution.SolutionStarted += started; a.Solution.SolutionCompleted += completed
    a.Solution.SolutionCancelled += cancelled; a.Solution.SolutionFaulted += faulted
    Rhino.Display.DisplayPipeline.DrawForeground += draw
    Rhino.RhinoApp.Idle += idle
    scriptcontext.sticky["nuclei_gh2_run_trace"] = (state, idle, started, completed, cancelled, faulted, draw)
    set_bool(ia[2], True); sa.Expire()
    a.Solution.Start(SolutionMode.Regular)
except:
    state["errors"].append(traceback.format_exc())
    finish("blocked", "trace initialization failed")
