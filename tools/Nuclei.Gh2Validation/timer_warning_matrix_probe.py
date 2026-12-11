"""Observe direct GH1 timer migration, idle behavior and explicit controls.

Each case runs on task-owned archive copies in an isolated Rhino process. The
reset input is overridden false, and later controls are explicit in-memory
mutations. Indirect/shared timers and exact cadence translation are untested.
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
case_mode = System.Environment.GetEnvironmentVariable("NUCLEI_TIMER_MATRIX_CASE") or "locked-direct"
result = {"status": "blocked", "scope": "archived 01 idle scheduling; reset disconnected and overridden false in memory", "case": case_mode, "hosts": {}, "event_log": []}
state = {"old": None, "new": None, "phase": "starting", "start": None, "last_sample": None,
         "gh1_started": 0, "gh1_ended": 0, "gh2_started": 0, "gh2_completed": 0,
         "gh2_cancelled": 0, "gh2_faulted": 0, "subscribed": False, "gh1_subscribed": False, "gh1_registered": False}
flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic


def progress(message):
    System.IO.File.WriteAllText(os.path.join(root, "progress.txt"), message)


def record_event(name):
    result["event_log"].append({"event": name, "phase": state["phase"], "utc": str(System.DateTime.UtcNow.ToString("O"))})


def gh1_start(sender, event): state["gh1_started"] += 1; record_event("gh1_started")
def gh1_end(sender, event): state["gh1_ended"] += 1; record_event("gh1_completed")
def gh2_start(sender, event): state["gh2_started"] += 1; record_event("gh2_started")
def gh2_end(sender, event): state["gh2_completed"] += 1; record_event("gh2_completed")
def gh2_cancel(sender, event): state["gh2_cancelled"] += 1; record_event("gh2_cancelled")
def gh2_fault(sender, event): state["gh2_faulted"] += 1; record_event("gh2_faulted")


def internal(obj, name):
    member = obj.GetType().GetField(name, flags)
    if member is None: raise Exception("missing solver field: " + name)
    return member.GetValue(obj)


def gh1_observation():
    old, solver = state["old"], state["gh1_solver"]
    return {"iteration": int(internal(solver, "iteration")),
            "solution_started": state["gh1_started"], "solution_completed": state["gh1_ended"],
            "schedule_delay_ms": int(old.ScheduleDelay),
            "document_enabled":bool(old.Enabled),
            "global_timer_block":bool(Grasshopper.Kernel.Special.GH_Timer.GlobalTimerBlock),
            "timers_locked": [bool(x.Locked) for x in state["timers"]],
            "gpu_fault": str(internal(solver, "gpuFaultMessage"))}


def gh2_observation():
    solver = state["gh2_solver"]
    observation = {"iteration": int(internal(solver, "iteration")),
            "solution_started": state["gh2_started"], "solution_completed": state["gh2_completed"],
            "solution_cancelled": state["gh2_cancelled"], "solution_faulted": state["gh2_faulted"],
            "run_after_solution": bool(internal(solver, "runAfterSolution")),
            "pending_continuation": internal(solver, "pendingContinuation") is not None,
            "gpu_fault": str(internal(solver, "gpuFaultMessage"))}
    try:
        data=solver.State.Data
        if data is None: raise Exception('solver solution data unavailable')
        observation['messages']=[{'level':str(m.Level),'text':str(m.Text),'info':str(m.Info)} for m in data.Messages]
    except: observation['messages_error']=traceback.format_exc()
    return observation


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
        if state.get("loader") is not None: state["loader"].Close(); state["loader"] = None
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
            # Remove only task-owned timers after idle, before explicit controls.
            for timer in state["timers"]:
                if not state["old"].RemoveObject(timer, False): raise Exception("could not remove timer before GH1 controls")
            state["timers"] = []
            state["phase"] = "gh1_controls"
            gh1_control_checks()
            state["old"].Enabled = False
            progress("GH1 idle complete; beginning GH2 single solution")
            from Grasshopper2.Doc import SolutionMode, CallStack
            from Grasshopper2.Parameters import Connections
            from System.Threading import CancellationTokenSource
            new, solver = state["new"], state["gh2_solver"]
            inputs = list(solver.Parameters.Inputs)
            result["hosts"]["gh2"] = {"samples": [], "reset_override": "disconnect reset sources and set false", "run_input_sources": len(list(inputs[2].Inputs)),
                                        "converted_controls_before_override": persistent_controls(solver)}
            Connections.DisconnectAllInputs(inputs[4], None)
            inputs[4].Set(System.Array[System.Boolean]([False])); inputs[4].Expire(); solver.Expire()
            new.Solution.SolutionStarted += gh2_start; new.Solution.SolutionCompleted += gh2_end
            new.Solution.SolutionCancelled += gh2_cancel; new.Solution.SolutionFaulted += gh2_fault
            state["subscribed"] = True
            state["phase"] = "gh2_initial"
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
            reopen_and_begin_idle()
        elif state["phase"] == "gh2_reopened_idle":
            if not sample("gh2_reopened"): return
            result["hosts"]["gh2_reopened"]["final"] = gh2_observation()
            state["phase"] = "gh2_controls"
            gh2_control_checks()
            result["status"] = "observed"
            result["interpretation"] = "Idle samples precede explicit control solves; reset and controls are overridden only as recorded. Direct timer interval and solution timestamps are logged; cadence equivalence, indirect/shared timers and other archives remain untested."
            finish()
    except:
        result["reason"] = traceback.format_exc(); finish()


def make_native():
    from Grasshopper2.Doc import Document
    from Grasshopper2.Parameters import Connections
    from Rhino.Geometry import Point3d
    from Eto.Drawing import PointF
    assembly = next(a for a in System.AppDomain.CurrentDomain.GetAssemblies() if a.GetName().Name == "Nuclei4.GH2")
    components = [System.Activator.CreateInstance(assembly.GetType("Nuclei4.GH2." + name)) for name in ("ConstructVoxels", "SlimeParticleGroup", "SolverGpu")]
    voxel, group, solver = components
    doc = Document.NewInertDocument()
    for i, component in enumerate(components):
        if not doc.Objects.Add(component, PointF(i * 200, 200)): raise Exception("native object creation failed")
    vi, gi, si = [list(c.Parameters.Inputs) for c in components]
    vo, go, so = [list(c.Parameters.Outputs) for c in components]
    vi[1].Set(System.Array[System.Int32]([16])); vi[2].Set(System.Array[System.Int32]([16]))
    gi[1].Set(System.Array[Point3d]([Point3d(4.5, 4.5, 0.5), Point3d(10.5, 10.5, 0.5)]))
    for i in (2, 3, 4, 6): si[i].Set(System.Array[System.Boolean]([False]))
    si[7].Set(System.Array[System.String](["WrapSettings True"]))
    for source, target in ((vo[0], gi[0]), (vo[0], si[0]), (go[0], si[1])):
        if not Connections.Connect(source, target, None): raise Exception("native connection failed")
    result["native_scope"] = "independently constructed 16x16, two particles, Run/Step/Reset false; GH1 archive is only a separate timing reference"
    return doc


def gh1_control_checks():
    from Grasshopper.Kernel.Types import GH_Boolean
    old, solver = state["old"], state["gh1_solver"]
    report = {"override": "task-owned timers removed after idle; one explicit solver solution then Reset=true", "before": gh1_observation()}
    solver.ExpireSolution(False); old.NewSolution(False)
    report["external_solution"] = gh1_observation()
    reset = solver.Params.Input[0]
    reset.SetPersistentData(GH_Boolean(True)); reset.ExpireSolution(False); solver.ExpireSolution(False); old.NewSolution(False)
    report["reset_true_solution"] = gh1_observation()
    report["external_iteration_delta"] = report["external_solution"]["iteration"] - report["before"]["iteration"]
    result["hosts"]["gh1"]["controls"] = report


def persistent_controls(solver):
    values = {}
    for index, name in ((2, "run"), (3, "step"), (4, "reset"), (6, "pause")):
        port = list(solver.Parameters.Inputs)[index]
        tree = port.PersistentDataWeak
        values[name] = {"sources": [str(x) for x in port.Inputs], "items": [] if tree is None else
                        [str(p.Item) for p in tree.NonNullPears if p is not None and p.Item is not None]}
    return values


def unhook_gh2(doc):
    doc.Solution.SolutionStarted -= gh2_start; doc.Solution.SolutionCompleted -= gh2_end
    doc.Solution.SolutionCancelled -= gh2_cancel; doc.Solution.SolutionFaulted -= gh2_fault
    state["subscribed"] = False


def hook_gh2(doc):
    doc.Solution.SolutionStarted += gh2_start; doc.Solution.SolutionCompleted += gh2_end
    doc.Solution.SolutionCancelled += gh2_cancel; doc.Solution.SolutionFaulted += gh2_fault
    state["subscribed"] = True


def reopen_and_begin_idle():
    from Grasshopper2.Doc import Document, DocumentIO, FileContents, BackupMethod, SolutionMode
    from Grasshopper2.Parameters import Connections
    from System.Threading import CancellationTokenSource
    progress("saving and reopening GH2 task-owned copy")
    new = state["new"]; solver = state["gh2_solver"]
    path = os.path.join(root, "timer-matrix-" + case_mode + ".ghz")
    before = persistent_controls(solver)
    if not DocumentIO(new, False, False, True, False).SaveCopy(path, FileContents.Small, getattr(BackupMethod, "None"), None):
        raise Exception("GH2 save copy failed")
    unhook_gh2(new); new.Close(); state["new"] = None
    prior = list(Document.AllDocuments)
    loader = Document.NewInertDocument(); state["loader"] = loader
    if not DocumentIO(loader, False, False, True, False).Open(path, System.Array[Document]([]), None):
        raise Exception("GH2 saved copy did not reopen")
    fresh = [d for d in Document.AllDocuments if not any(System.Object.ReferenceEquals(d, x) for x in prior)
             and d.File is not None and str(d.File.Path) == path]
    if len(fresh) != 1: raise Exception("could not identify reopened GH2 document")
    new = fresh[0]; state["new"] = new
    solver = next(x for x in new.Objects.PrimaryAndSecondary if x.GetType().FullName == "Nuclei4.GH2.SolverGpu")
    state["gh2_solver"] = solver
    result["hosts"]["gh2_reopened"] = {"samples": [], "path": path, "controls_before_save": before, "controls_after_open": persistent_controls(solver),
                                        "reset_override": "disconnect reset sources and set false after reopen"}
    result["hosts"]["gh2_reopened"]["persistent_controls_match"] = before == result["hosts"]["gh2_reopened"]["controls_after_open"]
    inputs = list(solver.Parameters.Inputs)
    Connections.DisconnectAllInputs(inputs[4], None); inputs[4].Set(System.Array[System.Boolean]([False])); inputs[4].Expire(); solver.Expire()
    state["gh2_started"] = state["gh2_completed"] = state["gh2_cancelled"] = state["gh2_faulted"] = 0
    hook_gh2(new)
    state["phase"] = "gh2_reopen_initial"
    solved = new.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
    snapshot = internal(solver, "snapshot")
    if str(solved.Phase) != "Completed" or snapshot is None: raise Exception("reopened GH2 initial solve failed")
    particle_count = int(snapshot.GetType().GetField("ParticleCount", flags).GetValue(snapshot))
    if particle_count <= 0: raise Exception("reopened GH2 solve has no particles")
    result["hosts"]["gh2_reopened"]["particles"] = particle_count
    result["hosts"]["gh2_reopened"]["initial"] = gh2_observation()
    state["phase"] = "gh2_reopened_idle"; state["start"] = System.DateTime.UtcNow; state["last_sample"] = None
    progress("waiting for reopened GH2 idle scheduling")


def gh2_control_checks():
    from Grasshopper2.Doc import SolutionMode
    from Grasshopper2.Parameters import Connections
    from System.Threading import CancellationTokenSource
    doc, solver = state["new"], state["gh2_solver"]
    inputs = list(solver.Parameters.Inputs)
    report = {"override": "disconnect Run/Step/Reset/Pause sources and set values explicitly", "before": gh2_observation()}
    for i in (2, 3, 4, 6): Connections.DisconnectAllInputs(inputs[i], None)
    def set_value(index, value):
        inputs[index].Set(System.Array[System.Boolean]([value])); inputs[index].Expire()
    def solve(label):
        solver.Expire(); solved = doc.Solution.StartWait(CancellationTokenSource(), SolutionMode.Regular)
        if str(solved.Phase) != "Completed": raise Exception(label + " did not complete")
        return gh2_observation()
    for i in (2, 3, 4, 6): set_value(i, False)
    report["run_false_stop"] = solve("run false")
    report["external_solution_run_step_false"] = solve("external solution")
    set_value(3, True); report["step_true"] = solve("step true")
    set_value(3, False); set_value(4, True); report["reset_true"] = solve("reset true")
    set_value(4, False); set_value(2, True); report["run_true"] = solve("run true")
    result["hosts"]["gh2_reopened"]["controls"] = report


try:
    clr.AddReference("Grasshopper2"); clr.AddReference("GH_IO")
    from GH_IO.Serialization import GH_Archive
    from Grasshopper.Kernel import GH_Document
    from Grasshopper.Kernel.Special import GH_Timer
    from Grasshopper.Kernel.Types import GH_Boolean
    from Grasshopper2.Doc import DocumentIO
    from Grasshopper2.Doc.Migration import MigrationLevel
    from Grasshopper2.Interop import IGH_Document
    progress("reading GH1 task-owned archive")
    archive = GH_Archive(); path = os.path.join(root, "01_Slime Intro.gh")
    if not archive.ReadFromFile(path): raise Exception("GH1 archive read failed")
    old = GH_Document(); state["old"] = old
    if not archive.ExtractObject(old, "Definition"): raise Exception("GH1 document extraction failed")
    result['source_document_enabled_before_fixture']=bool(old.Enabled)
    result['global_timer_block_at_conversion']=bool(GH_Timer.GlobalTimerBlock)
    old.Enabled = False
    timers = [x for x in old.Objects if x.GetType().FullName == "Grasshopper.Kernel.Special.GH_Timer"]
    if not timers: raise Exception("no archived GH1 timer")
    saved_timers = [{"locked": bool(x.Locked), "manual": bool(x.Manual), "interval_ms": int(x.Interval),
                     "targets": [str(t) for t in x.Targets], "recursive_targets": [str(t) for t in x.TargetsRecursive]} for x in timers]
    solver = next(x for x in old.Objects if x.GetType().FullName == "Nuclei4.SolverGPU")
    state["gh1_solver"] = solver
    result['gh1_solver_id']=str(solver.InstanceGuid)
    if not any(str(solver.InstanceGuid) in item["targets"] for item in saved_timers):
        raise Exception("timer does not directly target the archived solver")
    if len(timers)!=1: raise Exception('expected exactly one original timer for controlled mutation')
    primary=timers[0]
    if case_mode in ('unlocked-direct','shared-active','indirect-active'):
        primary.Locked=False; primary.Interval=500
    elif case_mode in ('locked-direct','locked-shared','multiple-mixed'):
        primary.Locked=True; primary.Interval=500
    elif case_mode=='manual-direct':
        primary.Locked=False; primary.Interval=0
        if not primary.Manual: raise Exception('manual timer mode not established')
    if case_mode in ('shared-active','locked-shared'):
        peers=[x for x in old.Objects if x.GetType().FullName=='Nuclei4.VoxelConstructor']
        if len(peers)!=1: raise Exception('shared timer peer ambiguous')
        primary.AddTarget(peers[0].InstanceGuid)
    if case_mode=='indirect-active':
        secondary=GH_Timer(); secondary.Locked=True; secondary.Interval=500
        old.AddObject(secondary,False)
        if not any(System.Object.ReferenceEquals(x,secondary) for x in old.Objects): raise Exception('adding indirect timer failed')
        secondary.AddTarget(solver.InstanceGuid); primary.RemoveTarget(solver.InstanceGuid); primary.AddTarget(secondary.InstanceGuid)
        timers.append(secondary)
        if str(solver.InstanceGuid) in [str(x) for x in primary.Targets] or str(solver.InstanceGuid) not in [str(x) for x in primary.TargetsRecursive]:
            raise Exception('indirect timer target chain not established')
    elif case_mode=='multiple-mixed':
        secondary=GH_Timer(); secondary.Locked=False; secondary.Interval=700
        old.AddObject(secondary,False)
        if not any(System.Object.ReferenceEquals(x,secondary) for x in old.Objects): raise Exception('adding second timer failed')
        secondary.AddTarget(solver.InstanceGuid); timers.append(secondary)
    elif case_mode in ("no-timer", "native-gh2"):
        for timer in timers:
            if not old.RemoveObject(timer, False): raise Exception("could not remove timer in task-owned document")
        timers = []
    state["timers"] = timers
    result['configured_timers']=[{'locked':bool(x.Locked),'manual':bool(x.Manual),'interval_ms':int(x.Interval),
        'targets':[str(t) for t in x.Targets], 'recursive_targets':[str(t) for t in x.TargetsRecursive]} for x in timers]
    flags_static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic
    convert = clr.GetClrType(DocumentIO).GetMethod("Convert1", flags_static)
    state["new"] = make_native() if case_mode == "native-gh2" else convert.Invoke(None, System.Array[object]([IGH_Document(old), MigrationLevel.Total]))
    if state["new"] is None: raise Exception("GH2 document creation failed")
    state["gh2_solver"] = next(x for x in state["new"].Objects.PrimaryAndSecondary if x.GetType().FullName == "Nuclei4.GH2.SolverGpu")
    result["hosts"]["gh1"] = {"samples": [], "saved_timers": saved_timers, "active_timer_override": case_mode, "timers_locked_after_override": [bool(x.Locked) for x in timers],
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
