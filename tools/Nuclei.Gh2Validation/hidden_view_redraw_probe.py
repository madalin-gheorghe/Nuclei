"""Bounded hidden-Rhino secondary-view redraw diagnostic, no capture/readback."""
import json
import os
import traceback
import System

root = System.Environment.GetEnvironmentVariable('NUCLEI_HIDDEN_VIEW_PROBE_ROOT')
result = {'status': 'blocked', 'scope': 'secondary viewport redraw callback diagnostic only; not a performance result',
          'capture_or_readback_requested': False, 'attempts': []}
view = None
pre_handler = None
foreground_handler = None
try:
    import Rhino
    from Rhino.Display import DisplayPipeline, DefinedViewportProjection
    from Rhino.Geometry import BoundingBox, Point3d
    from System.Drawing import Rectangle, Size
    if not root: raise Exception('task-owned result directory missing')
    doc = Rhino.RhinoDoc.ActiveDoc
    if doc is None: raise Exception('task-owned Rhino document unavailable')
    name = 'Nuclei hidden redraw probe ' + str(System.Guid.NewGuid())
    view = doc.Views.Add(name, DefinedViewportProjection.Top, Rectangle(0, 0, 640, 480), False)
    if view is None: raise Exception('secondary view creation failed')
    view.Size = Size(640, 480)
    viewport = view.ActiveViewport
    viewport.ChangeToParallelProjection(True)
    viewport.ZoomBoundingBox(BoundingBox(Point3d(0, 0, -0.5), Point3d(32, 32, 0.5)))
    mode = Rhino.Display.DisplayModeDescription.FindByName('Shaded')
    if mode is None: raise Exception('Shaded display mode unavailable')
    viewport.DisplayMode = mode
    target_id = str(viewport.Id)
    if not target_id or target_id == str(System.Guid.Empty): raise Exception('invalid viewport ID')
    result['view'] = {'name': name, 'viewport_id': target_id, 'requested_size': [640, 480],
                      'actual_viewport_size': [int(viewport.Size.Width), int(viewport.Size.Height)],
                      'display_mode': 'Shaded', 'camera': str(viewport.CameraLocation), 'direction': str(viewport.CameraDirection)}
    counts = {'pre': 0, 'foreground': 0, 'other_viewport': 0, 'capture_events': 0}
    def observe(kind, event):
        if str(event.Viewport.Id) != target_id:
            counts['other_viewport'] += 1
            return
        if bool(event.Display.IsInViewCapture):
            counts['capture_events'] += 1
            return
        counts[kind] += 1
    def pre_handler(sender, event): observe('pre', event)
    def foreground_handler(sender, event): observe('foreground', event)
    DisplayPipeline.PreDrawObjects += pre_handler
    DisplayPipeline.DrawForeground += foreground_handler
    # Keep both call types separate: redraw-all may trigger other views, whose
    # callbacks are counted but never treated as evidence for this viewport.
    for mode_name in ('view', 'all_views_now'):
        for attempt in range(5):
            before_pre, before_foreground = counts['pre'], counts['foreground']
            if mode_name == 'view': view.Redraw()
            else: doc.Views.Redraw(False)
            Rhino.RhinoApp.Wait()
            result['attempts'].append({'mode': mode_name, 'attempt': attempt + 1,
                                       'pre': counts['pre'] - before_pre,
                                       'foreground': counts['foreground'] - before_foreground})
    result['callbacks'] = counts
    valid = [item for item in result['attempts'] if item['pre'] > 0 and item['foreground'] > 0]
    result['valid_attempts'] = len(valid)
    if not valid:
        result['reason'] = 'No complete non-capture callback pair for the task-owned secondary viewport.'
    elif counts['capture_events']:
        result['reason'] = 'Unexpected capture callback encountered; redraw evidence not accepted.'
    else:
        result['status'] = 'callback_observed'
        result['qualification'] = 'Callback observation alone does not measure renderer output, GPU completion or viewport frame performance.'
except Exception:
    result['reason'] = traceback.format_exc()
finally:
    try:
        if pre_handler is not None: DisplayPipeline.PreDrawObjects -= pre_handler
        if foreground_handler is not None: DisplayPipeline.DrawForeground -= foreground_handler
    except Exception:
        result['status'] = 'blocked'; result['unsubscribe_error'] = traceback.format_exc()
    try:
        if view is not None:
            result['secondary_view_closed'] = bool(view.Close())
            if not result['secondary_view_closed']:
                result['status'] = 'blocked'; result['cleanup_error'] = 'Secondary view Close returned false.'
    except Exception:
        result['status'] = 'blocked'; result['cleanup_error'] = traceback.format_exc()
    if root:
        path = os.path.join(root, 'hidden-view-redraw.json')
        with open(path + '.tmp', 'w') as stream: json.dump(result, stream, indent=2, sort_keys=True)
        System.IO.File.Move(path + '.tmp', path, True)
