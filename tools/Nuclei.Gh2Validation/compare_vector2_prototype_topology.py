"""Independent ordered 13 topology comparison for the disposable prototype."""
import json
import sys
from pathlib import Path
import compare_vector2_topology as base

try:
    root=Path(sys.argv[1])
    data=json.loads((root/'archive-pilot.json').read_text(encoding='utf-8-sig'))
    case=next(x for x in data['cases'] if x['name']=='13_Vector Fields 2')
    old=[x for x in case['gh1_inventory'] if x['type']=='FieldComponents.CreatePointCharge']
    new=[x for x in case['gh2_inventory'] if x['type']=='FieldPrototypeProbe.PointChargePrototype']
    if len(old)!=1 or len(new)!=1: raise ValueError('prototype/source identity is absent or ambiguous')
    for a,b in (('Input','Inputs'),('Output','Outputs')):
        if [x['name'] for x in old[0]['ports'][a]] != [x['name'] for x in new[0]['ports'][b]]:
            raise ValueError('prototype Point Charge port names differ')
    base.TYPES['FieldComponents.CreatePointCharge']=('FieldPrototypeProbe.PointChargePrototype',None,None)
    base.SPECIAL_POSITIONS.pop('FieldComponents.CreatePointCharge',None)
    # This capture's separately positioned standalone point moved vertically;
    # preserve the explicit source/type/position identity check and fail closed.
    base.SPECIAL_POSITIONS['Grasshopper.Kernel.Parameters.Param_Point']=[((602.560,398.622),(572,397)),((1254.730,452.970),(1224,468))]
    result=base.compare(case)
    result['scope_limits']='Connected ordered wiring only; prototype Point Charge identified by unique type and port signature. Other GH1 interop identities inferred by type/position/ports; saved values, Strength behavior, full runtime and packaging unverified.'
    print(json.dumps(result,sort_keys=True))
except Exception as exc:
    print(json.dumps({'status':'blocked','reason':str(exc)}))
