# Chinese Navy cape and uniform variants

The Index Based Character Creator lists these pieces for `Human Female 3.0` and `Human Male 3.0`.

| Wardrobe slot | Display name | Supplied model | Triangles per race |
|---|---|---|---:|
| Shoulders | Chinese Navy Cape | Navy_Cape_China.glb | 4,997 |
| Helmet | Chinese Navy Cap II | Navy_Hat_China_2.glb | 5,178 |
| Chest | Chinese Navy Uniform II | Navy_Uniform_China_2.glb | 5,276 |

The cape equips independently over either Chinese Navy uniform. The cap retains the selected hairstyle. The second jacket covers its top underlayer and uses race-specific skin masks on its covered torso and arms.

The Cap II plume curves to the rear, about 75 degrees from its position in the supplied GLB. The cap body and fastening knob retain their original fit. `NavyChinaVariantsImporter.ImportCap()` updates only the two existing Cap II recipes after export.

## Export edits

`Chinese_Navy_Variants_UMA3.blend` contains both neutral UMA bodies and the separately fitted meshes with UMA bone weights. The hidden reference collection contains the supplied GLB geometry. The slot binding and neutral bone matrices are stored in Blender text blocks.

Run from the project root.

```powershell
blender -b ArtSource/Wardrobe/NavyChinaVariants/Chinese_Navy_Variants_UMA3.blend --python-exit-code 1 --python Tools/Wardrobe/WardrobeBatch/export_navy_china_variants.py
```

Run `NavyChinaVariantsImporter.Import()` through Unity CLI in Edit mode to update the indexed recipes and preserve their IDs.

## Fit verification

The second uniform's main chest cloth measures 1.49 cm on the female neutral body and 1.35 cm on the male neutral body. These are area-weighted median nearest-body distances from front-facing triangle centers. The corresponding sleeve medians are 1.28 cm and 1.54 cm. The six meshes retain their source triangle counts and UVs and have normalized skin weights.

Verified the three wardrobe entries, thumbnails, equip and removal on both races in Unity. Reviewed each outfit in idle and four phases of `Chal_Walk` and checked the cape with both uniform versions. The cap was checked with Military Hair on both races and with Left Part and long hair on the female race. The cape is bone-weighted and can still meet the jacket near the armhole in bent-arm poses.
