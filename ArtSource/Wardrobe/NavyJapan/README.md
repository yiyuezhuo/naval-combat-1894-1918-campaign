# Japanese Navy uniform

The Index Based Character Creator lists the four pieces for both `Human Female 3.0` and `Human Male 3.0`. Each race has its own fitted and weighted meshes and shares the supplied textures with the other race.

| Wardrobe slot | Display name | Supplied model | Triangles per race |
|---|---|---|---:|
| Chest | Japanese Navy Uniform | Navy_Uniform_Japan.glb | 4,967 |
| Legs | Japanese Navy Trousers | Navy_Bottom_Japan.glb | 5,133 |
| Helmet | Japanese Navy Cap | Navy_Hat_Japan.glb | 5,096 |
| Feet | Japanese Navy Shoes | Navy_Shoes_Japan.glb | 5,283 |

The cap keeps the selected hairstyle and has up to 19 mm of added room at the center of the crown. The jacket and trousers suppress their covered underwear slots. The shirt, trousers, and shoes use masks for their respective skin regions. The male masks target the male race's baked body slots.

## Export edits

The Blender file contains separate neutral bodies and editable outfits for the two races. The outfit meshes contain their UMA bone weights as vertex groups. The supplied GLBs are in the hidden reference collection. The neutral bone matrices and slot binding are stored in the file's text blocks.

Run from the project root:

```powershell
blender -b ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend --python-exit-code 1 --python Tools/Wardrobe/WardrobeBatch/export_navy_japan.py
```

Run `NavyJapanImporter.Import()` through Unity CLI in Edit mode to update the indexed recipes and preserve their IDs. The authoring script is available for refitting from the supplied GLBs with the neutral UMA positions and bind matrices exported to its references directory.

## Fit verification

Checked both neutral avatars and verified matching triangle counts, UVs and normalized weights. In Unity, each race showed one menu entry per piece. Verified equip, removal, re-equip, idle, and four phases of `Chal_Walk`. A narrow strip of ankle can show between the trouser hem and the low shoe opening.

Checked the revised cap with Military Hair on both races and with Left Part and long hair on the female race. The crown covers the hair on top, and the hair below the cap remains visible.

## Uniform II

`Navy_Uniform_Japan_2.glb` is available for both races as **Japanese Navy Uniform II** in `Chest`. The mesh has 4,995 triangles per race and uses the supplied texture and UVs. It fits over the Japanese Navy trousers and covers the top underlayer.

The editable mesh, neutral bodies and binding data are in `Japanese_Navy_Uniform_II_UMA3.blend`. Export that file with `Tools/Wardrobe/WardrobeBatch/export_navy_japan_variant.py` and run `NavyJapanImporter.ImportVariant()` through Unity CLI in Edit mode.

Neutral chest clearance measures 1.28 cm for Female and 1.54 cm for Male as area-weighted median distances from cloth triangle centers to the neutral body. The corresponding sleeve medians are 1.32 cm and 1.29 cm.

Checked both versions in the creator's Chest list and verified equip and removal of Uniform II on both races. Reviewed the fitted jacket with the matching trousers in idle and four phases of `Chal_Walk`. The armhole uses a continuous shoulder-to-sleeve weight transition, and some folds remain when the arms bend.

## Fitting the later officer uniforms

The paired male and female blocks in `Japanese_Navy_UMA3.blend` also drive the female cuts of the British, German, US, Spanish, French, Italian and Austro-Hungarian uniforms. After exporting an edited officer outfit with its own Blender exporter, fit its meshes from the project root. For example, to update the Austrian set:

```powershell
& $blender -b 'ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend' --python-exit-code 1 -P Tools/Wardrobe/WardrobeBatch/export_female_officer_uniforms.py -- NavyAustria
```

Omit `-- NavyAustria` to fit all seven collections. Once the female exports are present, run **Tools → Wardrobe → Import Female Naval Officer Uniforms** in Edit Mode. Both female races select the same recipe in the wardrobe. The navy caps adjust their fit for the anime head on equip.
