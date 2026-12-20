# Russian Navy uniform

The Index Based Character Creator lists these four pieces for `Human Female 3.0` and `Human Male 3.0`.

| Wardrobe slot | Display name | Source model | Triangles per race |
|---|---|---|---:|
| Helmet | Russian Navy Cap | Navy_Hat_Russia.glb | 3,062 |
| Chest | Russian Navy Uniform | Navy_Uniform_Russia.glb | 5,035 |
| Legs | Russian Navy Trousers | Navy_Pants_Russia.glb | 5,019 |
| Feet | Russian Navy Shoes | Nacy_Shoes_Russia.glb | 1,992 |

The long coat and trousers are independently equippable. The cap retains the selected hairstyle. Both races use the supplied UVs and textures. The coat's embedded JPEG is exported as a PNG for the wardrobe importer.

## Export edits

`Russian_Navy_UMA3.blend` contains the two neutral bodies, editable skinned wearables, source meshes and binding data.

Run from the project root.

```powershell
blender -b ArtSource/Wardrobe/NavyRussia/Russian_Navy_UMA3.blend --python-exit-code 1 --python Tools/Wardrobe/WardrobeBatch/export_navy_russia.py
```

Run `NavyRussiaImporter.Import()` through Unity CLI in Edit mode to update the indexed recipes and preserve their IDs.

The main chest cloth's area-weighted median nearest-body distance is 1.28 cm on the female neutral body and 1.56 cm on the male body. The corresponding sleeve measurements are 1.28 cm and 1.26 cm.

Verified equip, removal and re-equip for all four pieces on both races. Reviewed idle and four phases of `Chal_Walk`. The coat skirt follows the thighs and has extra space over the trousers. Small overlaps at the coat hem and under the epaulettes can still be visible from some angles. The cap was checked with Military Hair on both races and Left Part and long hair on the female race.
