# Austro-Hungarian General A and B

Both Anime Female presets appear under **Index Based Character Creator → Presets**. They adapt the project's Franz Conrad von Hötzendorf field uniform. Both use the lower Feldkappe with Conrad's roundel and original cap UVs, a red collar with three stars on each gold tab, the neck order, four small medals, a concealed placket and a brown belt.

| Preset | Chest | Legs | Socks | Feet |
| --- | --- | --- | --- | --- |
| A | Short Tunic | Box Pleat Skirt | Charcoal Opaque Tights | British Redcoat Lace Boots |
| B | Coat Dress | Included | Russian Admiral Sheer Black Tights | Russian Admiral Riding Boots |

The new clothing and cap also fit Human Female 3.0. The Ash Blonde Side-Part Bob uses the Anime Female Japanese Sailor bob mesh. The charcoal tights reuse the Midnight Blue Tights mesh, including its coverage under the boots. The six new items and both presets remain available under the historical filter.

## Editing and reimport

Open [AustrianGeneral.blend](AustrianGeneral.blend) and isolate the piece being edited. Preserve the armature, three UV layers and the tunic's `UMA_OuterPrefix`. The tunic hem follows the separate skirt's eight four-joint chains. The coat dress has its own eight chains and a folded return at centre back.

Export from the project root. Then run **UMA → Import Austro-Hungarian General Samples** in Unity Edit Mode.

```powershell
blender -b ArtSource/AnimeFemale/AustrianGeneral.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- AustrianGeneralCap AustrianGeneralTunic AustrianGeneralSkirt AustrianGeneralDress
```

To regenerate the editable source and maps, first run **UMA → Export Austrian General Cap Source**. These commands overwrite the editable source and maps. Repeat the export and import above afterwards.

```powershell
python Tools/AnimeFemale/paint_austrian_general.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_austrian_general.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit and checks

The median clearance in cm is measured from shell triangle centres to the neutral UMA30_Body, weighted by face area. The sample spans |x| below 0.114 m with z from 1.427 to 1.560 m for the chest and upper back, and 1.369 to 1.427 m for the front waist.

| Piece | Chest | Front waist | Upper back |
| --- | ---: | ---: | ---: |
| A tunic | 1.34 | 2.12 | 1.93 |
| B dress | 1.36 | 2.13 | 1.96 |

Keep the fitted jacket and hip coverage masks. The tunic and pleated skirt overlap inside the belt. The skirt solver follows the legs. In Sitting_Idle_Loop the default Human Female hands can sink into the skirt. The two Anime Female presets use shorter arm DNA for better lap contact.

Run [verify_austrian_general.csx](../../Tools/AnimeFemale/verify_austrian_general.csx) with Unity script eval in Creator Play Mode. The test clicks both presets, checks the icons, historical filter, clothing on both bodies, Addressables and skirt binding, and removes and restores the cap and separate skirt. Check Idle_Loop, Walk_Formal_Loop and Sitting_Idle_Loop visually. Save review captures in `AgentPreview/AustrianGeneral/`.
