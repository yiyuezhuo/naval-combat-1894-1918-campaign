"""Export the white-covered cap from the packed French uniform."""
from pathlib import Path
import sys

import bpy

ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tools/Wardrobe/Jellicoe'))
from export import export_outfit

cap=bpy.data.objects['PeakedCap']
cap.name='WhiteCap'
node=next(n for n in cap.data.materials[0].node_tree.nodes if n.type=='TEX_IMAGE')
node.image=bpy.data.images.load(str(ROOT/'.artifacts/guepratte/WhiteCap.png'))
node.image.pack()
for poly in cap.data.polygons:
    if len(poly.vertices)>60 and poly.center.z>2:
        for i in poly.loop_indices:
            cap.data.uv_layers.active.data[i].uv=(.503,.226)

export_outfit('NavyFrance',('WhiteCap',))
