"""Export editable skinned slots from AnimeFemale.blend, keeping the verified UMA bind pose."""
import copy
import sys
import json
from pathlib import Path
import bpy
sys.path.insert(0, str(Path(__file__).resolve().parent))
from uma_bones import extend_rig

out=Path.cwd()/'.artifacts/AnimeFemale'
out.mkdir(parents=True,exist_ok=True)
binding=json.loads(bpy.data.texts['UMA_SlotBinding.json'].as_string())

def vector(p):
    return dict(x=-p.x,y=p.y,z=p.z)

def export(obj):
    m=obj.data;m.calc_loop_triangles()
    corners={};indices=[]
    layers=[m.uv_layers[k].data for k in ('Atlas','FaceSpace','Neck')]
    for tri in m.loop_triangles:
        for loop in reversed(tri.loops):
            key=(m.loops[loop].vertex_index,*(tuple(layer[loop].uv) for layer in layers))
            if key not in corners:corners[key]=len(corners)
            indices.append(corners[key])
    src=copy.deepcopy(binding)
    outer_prefix = obj.get("UMA_OuterPrefix", obj.name+"Outer")
    bone_id=extend_rig(obj, src, ("VesperPanel", "CrimsonChapelPanel", "RoseChapelPanel", outer_prefix))
    positions=[];normals=[];uv=[[],[],[]];counts=[];weights=[]
    custom=m.attributes.get('UMA_ExportNormal')
    for vi,*coords in corners:
        v=m.vertices[vi];positions.append(vector(v.co));normals.append(vector(custom.data[vi].vector if custom else v.normal))
        for channel,p in zip(uv,coords):channel.append(dict(x=p[0],y=p[1]))
        w=sorted(((g.weight,bone_id[obj.vertex_groups[g.group].name]) for g in v.groups if g.weight>1e-7),reverse=True)
        total=sum(weight for weight,_ in w)
        assert total>0, (obj.name,vi)
        counts.append(len(w));weights.extend(dict(m_Weight=val/total,m_BoneIndex=i) for val,i in w)
    shapes=[]
    for key in list(m.shape_keys.key_blocks)[1:] if m.shape_keys else []:
        delta=[vector(key.data[i].co-m.vertices[i].co) for i,*_ in corners]
        shapes.append(dict(shapeName=key.name,frames=[dict(frameWeight=100,deltaVertices=delta,deltaNormals=[],deltaTangents=[])]))
    src.update(vertices=positions,normals=normals,uv=uv[0],uv2=uv[1],uv3=uv[2],vertexCount=len(positions),
               blendShapes=shapes,ManagedBonesPerVertex=counts,ManagedBoneWeights=weights,
               subMeshCount=1,submeshes=[dict(smtID=0,triangles=indices,lodRanges=[dict(offset=0,count=len(indices))])])
    (out/(obj.name+'.json')).write_text(json.dumps(src,separators=(',',':')))
    print(obj.name,len(positions),len(indices)//3,len(shapes))
requested = sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else ('AnimeBaseHead','ForeheadBob','ShionaLongHair')
for name in requested:
    export(bpy.data.objects[name])
