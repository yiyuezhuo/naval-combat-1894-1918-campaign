"""Export clothing-bone hierarchy and inverse bind matrices in UMA mesh space."""
import zlib
from mathutils import Matrix


def extend_rig(obj, src, prefixes):
    """Include garment-specific deform bones in this slot only, in UMA's bind space."""
    names = {b["hash"]: b["name"] for b in src["umaBones"]}
    indices = {names[h]: i for i, h in enumerate(src["boneNameHashes"]) if h in names}
    groups = [g for g in obj.vertex_groups if g.name.startswith(prefixes)]
    if not groups:
        return indices
    mirror = Matrix.Diagonal((-1, 1, 1, 1))
    def add(bone):
        if bone.name in indices:
            return
        add(bone.parent)
        parent_id = indices[bone.parent.name]
        parent_bind = src['bindPoses'][parent_id]
        parent_inverse = Matrix([[parent_bind[f'e{r}{c}'] for c in range(4)] for r in range(4)])
        rest = mirror @ bone.matrix_local @ mirror
        position, rotation, scale = (parent_inverse @ rest).decompose()
        h = zlib.crc32(bone.name.encode())
        h = h if h < 2**31 else h - 2**32
        indices[bone.name] = len(src['boneNameHashes'])
        src['umaBones'].append(dict(name=bone.name, hash=h, parent=src['boneNameHashes'][parent_id],
            position=dict(zip('xyz', position)), rotation={k:getattr(rotation,k) for k in 'xyzw'},
            scale=dict(zip('xyz', scale))))
        src['boneNameHashes'].append(h)
        inverse = rest.inverted()
        src['bindPoses'].append({f'e{r}{c}':inverse[r][c] for r in range(4) for c in range(4)})
    rig = obj.find_armature()
    for group in groups:
        add(rig.data.bones[group.name])
    src['umaBones'].sort(key=lambda b:b['hash'])
    src['umaBoneCount'] = len(src['umaBones'])
    return indices
