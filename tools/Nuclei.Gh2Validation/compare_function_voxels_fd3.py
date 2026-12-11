"""FD3 15 topology/input audit with capture-specific interop pivot checks."""
import json, sys
from pathlib import Path
import compare_function_voxels_topology as topology
import compare_persistent_inputs_all as persistent

# These identities are inferred from converted positions and port signatures;
# they do not prove the host interop wrapper's underlying owner.
topology.SPECIAL_POSITIONS['DendroGH.VolumeSettings'] = [((1616,912),(1617,911))]
topology.SPECIAL_POSITIONS['MeshEdit.GH_Component_UnifyMeshNormals'] = [((1803,818),(1804,816))]
topology.SPECIAL_POSITIONS['Grasshopper.Kernel.Special.GH_NumberSlider'] = [((1448.253,225.091),(1631,225)),((1375.374,872.738),(1377,872))]
topology.SPECIAL_POSITIONS['Grasshopper.Kernel.Parameters.Param_Mesh'] = [((1904.799,818.650),(1874,817))]
try:
    root=Path(sys.argv[1])
    data=json.loads((root/'archive-pilot.json').read_text(encoding='utf-8-sig'))
    matches=[x for x in data['cases'] if x['name']=='15_Function Voxels']
    if len(matches)!=1: raise ValueError('example 15 missing or ambiguous')
    result=topology.compare(matches[0]) if sys.argv[2]=='topology' else persistent.compare(root,'15_Function Voxels')
    result['identity_caveat']='Interop ownership inferred by position and port signatures, not directly inspected.'
    print(json.dumps(result,sort_keys=True))
except Exception as exc:
    print(json.dumps({'status':'blocked','reason':str(exc)}))
