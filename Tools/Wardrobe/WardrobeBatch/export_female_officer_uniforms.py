"""Fit the officer wardrobe exports against the paired male/female naval blocks.

Run with Blender on ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend
after exporting the desired officer uniform(s). Optional arguments after --
are outfit directories (e.g. NavyFrance). Unity imports the fitted files via
Tools/Wardrobe/Import Female Naval Officer Uniforms.
"""
import json
from pathlib import Path
import sys

import bpy
from mathutils.kdtree import KDTree
import numpy as np

ROOT = Path(__file__).resolve().parents[3]
EXPORTS = ROOT / '.artifacts/wardrobe'
OUTFITS = ('Jellicoe','Scheer','NavyUS','NavySpain','NavyFrance','NavyItaly','NavyAustria')


class FitField:
    def __init__(self, part):
        male, female = [bpy.data.objects[sex+' '+part].data for sex in ('Male','Female')]
        if len(male.vertices)!=len(female.vertices) or len(male.polygons)!=len(female.polygons):
            raise ValueError('Mismatched reference topology for '+part)
        self.points = np.array([v.co[:] for v in male.vertices])
        self.displacement = np.array([v.co[:] for v in female.vertices])-self.points
        self.tree = KDTree(len(self.points))
        for i,p in enumerate(self.points):
            self.tree.insert(p,i)
        self.tree.balance()

    def sample(self, points):
        # A smooth patch average preserves buttons, embroidered boards and UV seams.
        neighbors=np.array([[i for _,i,_ in self.tree.find_n(p,24)] for p in points])
        vectors=self.points[neighbors]-points[:,None,:]
        w=1/(.00010+np.sum(vectors*vectors,axis=2))**2
        w/=w.sum(axis=1,keepdims=True)
        return np.einsum('nk,nkj->nj',w,self.displacement[neighbors])


def matrices(sex):
    rows=json.loads(bpy.data.texts[sex+' neutral matrices'].as_string())
    return np.array([r['matrix'] if r else [0.]*16 for r in rows]).reshape(-1,4,4)


def vectors(rows):
    return np.array([[v[k] for k in 'xyz'] for v in rows])


def encode(points):
    return [dict(zip('xyz',p)) for p in points.tolist()]


def unity_to_blender(v):
    return np.column_stack((-v[:,0], -v[:,2], v[:,1]))


def blender_to_unity(v):
    return np.column_stack((-v[:,0], v[:,2], -v[:,1]))


def fit(folder,fields,male_pose,female_pose):
    data=json.loads((folder/'Male.json').read_bytes())
    positions=vectors(data['vertices'])
    normals=vectors(data['normals'])
    weights=data['ManagedBoneWeights']
    bones=[w['m_BoneIndex'] for w in weights]
    mass=np.array([w['m_Weight'] for w in weights])[:,None,None]
    offsets=np.cumsum([0]+data['ManagedBonesPerVertex'][:-1])
    old=np.add.reduceat(male_pose[bones]*mass,offsets,axis=0)
    new=np.add.reduceat(female_pose[bones]*mass,offsets,axis=0)
    posed=np.einsum('nij,nj->ni',old[:,:3,:3],positions)+old[:,:3,3]
    points=unity_to_blender(posed)
    xyz,indices=np.unique(np.round(points,6),axis=0,return_inverse=True)
    def displacement(p):
        if folder.name in ('PeakedCap','WhiteCap'):
            # The paired neutral caps have identical cut and headband dimensions.
            return fields['Hat'].sample(p)
        if folder.name=='ServiceTrousers':
            return fields['Bottom'].sample(p)
        upper=fields['Uniform'].sample(p)
        lower=fields['Bottom'].sample(p)
        t=np.clip((1.20-p[:,2])/.13,0,1)[:,None]
        if folder.name=='BoatCloak':
            # Keep the loose hem hanging from the hips, without imprinting the legs.
            upper=fields['Uniform'].sample(np.column_stack([p[:,0]*.76,p[:,1]*.84,p[:,2]]))
            lower*=.28
        return upper+(lower-upper)*(t*t*(3-2*t))
    delta=displacement(xyz)
    # Transport authored split normals through the same smooth deformation.
    jac=np.broadcast_to(np.eye(3),(len(xyz),3,3)).copy()
    for axis in range(3):
        step=np.eye(3)[axis]*.003
        jac[:,:,axis]+=(displacement(xyz+step)-displacement(xyz-step))/.006
    posed+=blender_to_unity(delta[indices])
    result=np.linalg.solve(new[:,:3,:3],(posed-new[:,:3,3])[...,None])[...,0]
    posed_norm=np.linalg.solve(old[:,:3,:3].transpose(0,2,1),normals[...,None])[...,0]
    normal=np.linalg.solve(jac[indices].transpose(0,2,1),unity_to_blender(posed_norm)[...,None])[...,0]
    normal=blender_to_unity(normal)
    normal=np.einsum('nji,nj->ni',new[:,:3,:3],normal)
    normal/=np.linalg.norm(normal,axis=1,keepdims=True)
    if not (np.isfinite(result).all() and np.isfinite(normal).all()):
        raise ValueError('Invalid fit for '+str(folder))
    data.update(vertices=encode(result),normals=encode(normal))
    (folder/'Female.json').write_text(json.dumps(data,separators=(',',':')),encoding='utf-8')
    print('Fitted',folder.parent.name,folder.name,len(result),'vertices')


fields={name:FitField(name) for name in ('Hat','Uniform','Bottom')}
male,female=matrices('Male'),matrices('Female')
for outfit in sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else OUTFITS:
    if outfit not in OUTFITS:
        raise ValueError('No officer fitting block defined for '+outfit)
    # Discover parts from checked-in wardrobe assets, not stale export directories.
    recipes=sorted(p for p in (ROOT/'Assets/ImportedWardrobe'/outfit).glob('*/*_Recipe.asset')
                   if p.name.endswith('Male_Recipe.asset'))
    if not recipes:
        raise ValueError('No wardrobe recipes for '+outfit)
    for recipe in recipes:
        if recipe.parent.name!='FacialHair':
            fit(EXPORTS/outfit/recipe.parent.name,fields,male,female)
