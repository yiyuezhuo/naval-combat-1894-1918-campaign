"""Build the open boat cloak, reefer and soft-crowned cap on the fitted male naval block."""
import math
from pathlib import Path
import sys
import bpy
import numpy as np

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tools/Wardrobe/Jellicoe'))
import build as naval

naval.WORK=ROOT/'.artifacts/haus'
button_rows=[207,235,263,291,319,347]
def left_column(row):
    return 296-np.interp(row,[195,350],[36,26])
def right_column(row):
    return 296+np.interp(row,[195,350],[36,26])
coat=naval.coat([left_column,right_column],button_rows)
cap=naval.cap([])
# Keep the crown broad and low over the narrower black band and patent peak.
rings=[(.100,.134,1.895,.002),(.105,.137,1.903,.003),(.109,.142,1.923,.004),
       (.111,.145,1.939,.004),(.122,.148,1.951,.006),(.140,.158,1.962,.008),
       (.141,.159,1.976,.009),(.127,.149,1.989,.007),(.104,.130,1.997,.006),
       (.053,.069,2.004,.003),(.001,.001,2.006,.001)]
for j,(rx,ry,z,tilt) in enumerate(rings):
    for i in range(81):
        a=math.tau*i/80-math.pi
        cap.data.vertices[81*j+i].co=(rx*math.sin(a),.021-ry*math.cos(a)+(.006*max(0,-math.cos(a)) if j<4 else 0),z+tilt*math.cos(a))
cap.data.update()

def boat_cloak():
    mesh=naval.Surface()
    # Front half-angle, outer radii and back sweep at each level. The open
    # fronts frame the double-breasted buttons. The shoulder slits release the arms.
    levels=[(1.722,.095,.110,.72),(1.707,.126,.126,.70),(1.677,.190,.144,.67),
            (1.644,.236,.162,.64),(1.61,.262,.174,.62),(1.54,.293,.192,.60),
            (1.45,.306,.201,.59),(1.34,.312,.212,.57),(1.22,.320,.221,.53),
            (1.09,.325,.224,.51),(.91,.335,.237,.49),(.72,.346,.248,.49),
            (.52,.361,.260,.50),(.35,.373,.275,.51),(.249,.377,.279,.52),
            (.245,.374,.277,.52)]
    steps=96
    rows=[]
    for z,rx,ry,opening in levels:
        row=[]
        slit=np.interp(z,[1.34,1.45,1.54,1.61,1.644,1.677],[0,.10,.22,.20,.12,0])
        for i in range(steps+1):
            u=i/steps
            a=np.interp(i,[0,19,20,76,77,96],
                        [opening,1.65-slit,1.65+slit,math.tau-1.65-slit,
                         math.tau-1.65+slit,math.tau-opening])
            fall=np.clip((1.65-z)/.88,0,1)
            fluting=(.003+.014*fall)*math.cos(10*a+.4*fall)
            x=(rx+fluting)*math.sin(a)
            y=.038-(ry+fluting)*math.cos(a)+.026*fall
            h=z+fall*(.011*math.cos(8*a)+.026*math.cos(a))
            side='Left' if x>0 else 'Right'
            arm=np.clip(1-abs(z-1.636)/.117,0,1)*abs(math.sin(a))**4*.52
            hip=np.clip((1.51-z)/.35,0,1)
            leg=.20*fall*abs(math.sin(a)) if z<1.1 else 0
            weights=[('Spine1',(1-hip)*(1-arm)),(side+'Shoulder',(1-hip)*arm),
                     ('Hips',hip-leg),(side+'UpLeg',leg)]
            weights=[(n,float(w)) for n,w in weights if w>1e-6]
            idx=mesh.vert((x,y,h),weights)
            row.append((idx,(u,1-(1.722-z)/1.477)))
        rows.append(row)
    for j,(upper,lower) in enumerate(zip(rows,rows[1:])):
        for i in range(steps):
            # Open under each shoulder, bounded by the overlapping front drape.
            if i in (19,76):
                continue
            quad=[upper[i],lower[i],lower[i+1],upper[i+1]]
            mesh.face([p[0] for p in quad],[p[1] for p in quad])
    return mesh.mesh('BoatCloak')

cloak=boat_cloak()
body=bpy.data.objects['Male neutral UMA3']
for obj in list(bpy.data.objects):
    if obj not in (coat,cap,cloak,body):
        bpy.data.objects.remove(obj,do_unlink=True)
for col in list(body.users_collection):
    col.objects.unlink(body)
bpy.context.scene.collection.objects.link(body)
body.hide_render=True
body.hide_set(True)
bpy.data.orphans_purge(do_recursive=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'ArtSource/Wardrobe/NavyAustria/Haus service uniform.blend'),compress=True)
