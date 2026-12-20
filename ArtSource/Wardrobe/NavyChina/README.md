# Chinese Navy uniform

The Index Based Character Creator lists four independently equippable pieces for `Human Female 3.0` and `Human Male 3.0`. Each race has fitted meshes with its own UMA bone weights. Both races use the textures from the supplied GLBs.

| Wardrobe slot | Display name | Supplied model | Triangles per race |
|---|---|---|---:|
| Helmet | Chinese Navy Cap | Navy_Hat_China.glb | 5,270 |
| Chest | Chinese Navy Uniform | Navy_Uniform_China.glb | 5,207 |
| Legs | Chinese Navy Trousers | Navy_Pants_China.glb | 4,966 |
| Feet | Chinese Navy Boots | Navy_Shoes_China.glb | 5,228 |

The cap keeps the selected hairstyle. The trousers fit inside the boot shafts and share the ankle weight transition with the boots. The jacket and trousers suppress their covered underlayers. The skin masks target the appropriate body slots for each race.

## Export edits

`Chinese_Navy_UMA3.blend` contains the two neutral bodies, editable meshes with UMA bone weights as vertex groups, and the source meshes in the hidden reference collection. The Blender text blocks contain the neutral bone matrices and slot binding data.

Run from the project root.

```powershell
blender -b ArtSource/Wardrobe/NavyChina/Chinese_Navy_UMA3.blend --python-exit-code 1 --python Tools/Wardrobe/WardrobeBatch/export_navy_china.py
```

Run `NavyChinaImporter.Import()` through Unity CLI in Edit mode to update the indexed recipes and preserve their IDs.

## Fit verification

Verified the source triangle counts, UVs, and normalized weights. In Unity, checked equip, removal, and re-equip for each item on both races and reviewed the outfit in idle and four phases of `Chal_Walk`. Cap checks covered Military Hair on both races and Left Part and long hair on the female race. Some strands can still meet the lower edge of the band at the back.
