"""Export just the edited male pieces and render their actual wardrobe thumbnails."""
import json
import sys
from pathlib import Path
import bpy
import numpy as np
ROOT=Path(__file__).resolve().parents[3]
sys.path.insert(0,str(ROOT/'Tools/Wardrobe/WardrobeBatch'))
from export_navy_japan import export_mesh, render_thumbnail

def export_outfit(outfit, pieces):
    binding=json.loads(bpy.data.texts['UMA_SlotBinding.json'].as_string())
    names={row['hash']:row['name'] for row in binding['umaBones']}
    indices={names[h]:i for i,h in enumerate(binding['boneNameHashes']) if h in names}
    bones=json.loads(bpy.data.texts['Male neutral matrices'].as_string())
    matrices=np.array([e['matrix'] if e else [0.]*16 for e in bones]).reshape(-1,4,4)
    for name in pieces:
        obj=bpy.data.objects[name]
        folder=ROOT/'.artifacts/wardrobe'/outfit/name
        folder.mkdir(parents=True,exist_ok=True)
        export_mesh(obj,binding,matrices,indices,folder/'Male.json')
        image=next(n.image for n in obj.data.materials[0].node_tree.nodes if n.type=='TEX_IMAGE')
        (folder/'BaseColor.png').write_bytes(image.packed_file.data)
        render_thumbnail(obj,bpy.context.scene,folder)


if __name__ == "__main__":
    export_outfit("Jellicoe", ("ServiceCoat", "PeakedCap", "ServiceTrousers"))
