"""Observe an archived locked GH1 timer versus converted GH2 Run during real idle.

Both documents are task-owned. Reset alone is overridden to false in memory.
The probe makes one explicit solve per host; subsequent solves must arise from
normal Rhino idle scheduling. This is diagnostic evidence, not release acceptance.
"""
import clr
import json
import os
import traceback
import System
import Rhino
import Grasshopper
from System.Reflection import BindingFlags

root = System.Environment.GetEnvironmentVariable("NUCLEI_TIMER_IDLE_ROOT")
duration = float(System.Environment.GetEnvironmentVariable("NUCLEI_TIMER_IDLE_SECONDS") or "5")
result = {"status": "blocked", "scope": "archived 01 idle scheduling; reset disconnected and overridden false in memory", "hosts": {}}
state = {"old": None, "new": None, "phase": "starting", "start": None, "last_sample": None,
         "gh1_started": 0, "gh1_ended": 0, "gh2_started": 0, "gh2_completed": 0,
         "gh2_cancelled": 0, "gh2_faulted": 0, "subscribed": False, "gh1_subscribed": False, "gh1_registered": False}
flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic


def progress(message):
    System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), message)


def gh1_start(sender, event): state["gh1_started"] += 1
def gh1_end(sender, event): state["gh1_ended"] += 1
def gh2_start(sender, event): state["gh2_started"] += 1
def gh2_end(sender, event): state["gh2_completed"] += 1
def gh2_cancel(sender, event): state["gh2_cancelled"] += 1
def gh2_fault(sender, event): state["gh2_faulted"] += 1


def internal(obj, name):
    member = obj.GetType().GetField(name, flags)
    if member is None: raise Exception("missing solver field: " + name)
    return member.GetValue(obj)


def gh1_observation():
    old, solver = state["old"], state["gh1_solver"]
    return {"iteration": int(internal(solver, "iteration")),
            "solution_started": state["gh1_started"], "solution_completed": state["gh1_ended"],
            "schedule_delay_ms": int(old.ScheduleDelay),
            "timers_locked": [bool(x.Locked) for x in state["timers"]],
            "gpu_fault": str(internal(solver, "gpuFaultMessage"))}


def gh2_observation():
    solver = state["gh2_solver"]
    return {"iteration": int(internal(solver, "iteration")),
            "solution_started": state["gh2_started"], "solution_completed": state["gh2_completed"],
            "solution_cancelled": state["gh2_cancelled"], "solution_faulted": state["gh2_faulted"],
            "run_after_solution": bool(internal(solver, "runAfterSolution")),
            "pending_continuation": internal(solver, "pendingContinuation") is not None,
            "gpu_fault": str(internal(solver, "gpuFaultMessage"))}


def finish():
    try:
        Rhino.RhinoApp.Idle -= on_idle
        old, new = state["old"], state["new"]
        if old is not None:
            old.Enabled = False
            if state["gh1_subscribed"]:
                old.SolutionStart -= gh1_start; old.SolutionEnd -= gh1_end
            if state["gh1_registered"]:
                Grasshopper.Instances.DocumentServer.RemoveDocument(old)
            old.Dispose(); state["old"] = None
        if new is not None:
            if state["subscribed"]:
                new.Solution.SolutionStarted -= gh2_start; new.Solution.SolutionCompleted -= gh2_end
                new.Solution.SolutionCancelled -= gh2_cancel; new.Solution.SolutionFaulted -= gh2_fault
            # Close releases document resources and handlers without attempting
            # to remove secondary component ports as top-level objects.
            new.Close()
            state["new"] = None
    except:
        result["cleanup_error"] = traceback.format_exc()
        result["status"] = "blocked"
    temp = os.path.join(root, "timer-idle.json.tmp")
    System.IO.File.WriteAllText(temp, json.dumps(result, indent=2, allow_nan=False))
    System.IO.File.Move(temp, os.path.join(root, "timer-idle.json"))
    progress("result written; requesting task-owned Rhino exit")
    Rhino.RhinoApp.RunScript("_-Exit _Enter", False)


def sample(host):
    now = System.DateTime.UtcNow
    if state["last_sample"] is None or (now - state["last_sample"]).TotalSeconds >= 0.25:
        observation = gh1_observation() if host == "gh1" else gh2_observation()
        observation["elapsed_seconds"] = (now - state["start"]).TotalSeconds
        result["hosts"][host]["samples"].append(observation)
        state["last_sample"] = now
    return (now - state["start"]).TotalSeconds >= duration


def on_idle(sender, event):
    try:
        if state["phase"] == "gh1_idle":
            if not sample("gh1"): return
            result["hosts"]["gh1"]["final"] = gh1_observation()
            state["old"].Enabled = False
            progress("GH1 idle complete; beginning GH2 single solution")
            from Grasshopper2.Doc import SolutionMode, CallStack
            from Grasshopper2.Parameters import Connections
            from System.Threading import CancellationTokenSource
            new, solver = state["new"], state["gh2_solver"]
            inputs = list(solver.Parameters.Inputs)
            result["hosts"]["gh2"] = {"samples": [], "reset_override": "disconnect reset sources and set false", "run_input_sources": len(list(inputs[2].Inputs))}
            Connections.DisconnectAllInputs(inputs[4], None)
            inputs[4].Set(System.Array[System.Boolean]([False])); inputs[4].Expire(); solver.Expire()
            new.Solution.SolutionStarted += gh2_start; new.Solution.SolutionCompleted += gh2_end
            new.Solution.SolutionCancelled += gh2_cancel; new.Solution.SolutionFaulted += gh2_fault
            state["subscribed"] = True
            solved = new.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
            result["hosts"]["gh2"]["initial_solution_phase"] = str(solved.Phase)
            if str(solved.Phase) != "Completed": raise Exception("GH2 initial solution did not complete")
            snapshot = internal(solver, "snapshot")
            if snapshot is None: raise Exception("GH2 initial solution did not create a solver snapshot")
            particle_count = int(snapshot.GetType().GetField("ParticleCount", flags).GetValue(snapshot))
            if particle_count <= 0: raise Exception("GH2 initial solution has no particles")
            result["hosts"]["gh2"]["particles"] = particle_count
            stack = clr.GetClrType(CallStack).GetProperty("Empty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(None)
            method = inputs[2].GetType().GetMethod("GetAllSourceTrees", flags)
            trees = method.Invoke(inputs[2], System.Array[object]([solved, stack, System.Array[System.Guid](list(inputs[2].Inputs))]))
            result["hosts"]["gh2"]["run_source_values"] = [str(pear.Item) for tree in trees if tree is not None for pear in tree.NonNullPears if pear is not None and pear.Item is not None]
            result["hosts"]["gh2"]["initial"] = gh2_observation()
            state["phase"] = "gh2_idle"; state["start"] = System.DateTime.UtcNow; state["last_sample"] = None
            progress("waiting for GH2 idle scheduling")
        elif state["phase"] == "gh2_idle":
            if not sample("gh2"): return
            result["hosts"]["gh2"]["final"] = gh2_observation()
            result["status"] = "observed"
            result["interpretation"] = "Compare changes since each initial solution; no additional solutions were forced by the probe."
            finish()
    except:
        result["reason"] = traceback.format_exc(); finish()


try:
    clr.AddReference("Grasshopper2"); clr.AddReference("GH_IO")
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Types import GH_Boolean
    from Grasshopper2.Doc import DocumentIO
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    progress("reading GH1 task-owned archive")
    archive = GH_Archive(); path = os.path.join(root, "01_Slime Intro.gh")
    if not archive.ReadFromFile(path): raise Exception("GH1 archive read failed")
    old = GH_Document(); state["old"] = old
    if not archive.ExtractObject(old, "Definition"): raise Exception("GH1 document extraction failed")
    old.Enabled = False
    timers = [x for x in old.Objects if x.GetType().FullName == "Grasshopper.Kernel.Special.GH_Timer"]
    if not timers: raise Exception("no archived GH1 timer")
    state["timers"] = timers
    solver = next(x for x in old.Objects if x.GetType().FullName == "Nuclei4.SolverGPU")
    state["gh1_solver"] = solver
    flags_static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
    convert = clr.GetClrType(DocumentIO).GetMethod("Convert1", flags_static)
    state["new"] = convert.Invoke(None, System.Array[object]([IGH_Document(old), MigrationLevel.Total]))
    if state["new"] is None: raise Exception("GH2 conversion failed")
    state["gh2_solver"] = next(x for x in state["new"].Objects.PrimaryAndSecondary if x.GetType().FullName == "Nuclei4.GH2.SolverGpu")
    result["hosts"]["gh1"] = {"samples": [], "saved_timers_locked": [bool(x.Locked) for x in timers],
                                "reset_override": "disconnect reset sources and set false"}
    reset = solver.Params.Input[0]
    result["hosts"]["gh1"]["reset_source_count_before_override"] = int(reset.SourceCount)
    reset.RemoveAllSources(); reset.SetPersistentData(GH_Boolean(False)); reset.ExpireSolution(False)
    old.SolutionStart += gh1_start; old.SolutionEnd += gh1_end; state["gh1_subscribed"] = True
    Grasshopper.Instances.DocumentServer.AddDocument(old); state["gh1_registered"] = True; old.Enabled = True
    progress("GH1 single initial solution")
    old.NewSolution(True)
    if internal(solver, "fullSolverEngine") is None: raise Exception("GH1 initial solution did not create a GPU session")
    particle_count = int(internal(solver, "particles").Count)
    if particle_count <= 0: raise Exception("GH1 initial solution has no particles")
    result["hosts"]["gh1"]["particles"] = particle_count
    result["hosts"]["gh1"]["initial"] = gh1_observation()
    state["phase"] = "gh1_idle"; state["start"] = System.DateTime.UtcNow
    progress("waiting for GH1 idle scheduling")
    Rhino.RhinoApp.Idle += on_idle
except:
    result["reason"] = traceback.format_exc()
    finish()
