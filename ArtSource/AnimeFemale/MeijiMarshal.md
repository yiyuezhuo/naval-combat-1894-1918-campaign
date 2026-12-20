# Meiji Marshal A, B and C

Choose **Meiji Marshal A**, **B** or **C** in **Index Based Character Creator → Presets**. These Anime Female variations use the existing Ōyama Iwao uniform as the reference for the kepi and ceremonial details. They share one face, a red sash with ivory borders, a laurel collar, bullion epaulettes and white gloves. The three hairstyles use the Anime Female head. Both kepis, the three coats and the breeches also fit Human Female 3.0. All nine items and the presets remain available with the historical filter enabled.

| Preset | Chest | Legs and footwear | Hair and headgear |
| --- | --- | --- | --- |
| A | Tailcoat with two scarlet-lined tails | Ivory Riding Breeches and Russian Admiral riding boots | Ebony High Ponytail and Plumed Kepi |
| B | Furisode with striped obi and embroidered overlap | Black tights and lace boots | Gold Hairpin Chignon and Plumed Kepi |
| C | Petal Dress with a striped ivory underskirt | Charcoal Opaque Tights and buckle shoes | Ebony Wavy Bob and Tilted Kepi |

## Reimport

Edit [MeijiMarshal.blend](MeijiMarshal.blend) by isolating the required meshes. Keep the armature, bone names and three UV sets intact. The reverse faces marked in FaceSpace use the fabric shader's lining offset. The two kepis reference the original Oyama cloth atlas.

Run the following from the project root, then choose **UMA → Import Meiji Marshal Samples** in Edit Mode. This updates the indexed recipes, their Addressables and the Creator's preset list.

```powershell
blender -b ArtSource/AnimeFemale/MeijiMarshal.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- MeijiMarshalCap MeijiMarshalTiltCap MeijiMarshalBreeches MeijiMarshalTailcoat MeijiMarshalFurisode MeijiMarshalBellDress MeijiMarshalPonytail MeijiMarshalBun MeijiMarshalBob
```

To rebuild the editable file from scratch, first use **UMA → Export Meiji Marshal Sources** for the original female kepi and trouser pattern. The next commands overwrite the generated maps and Blender source. Export and import again afterwards.

```powershell
python Tools/AnimeFemale/paint_meiji_marshal.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_meiji_marshal.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit and motion

The three fitted shells share median clearance of 1.36 cm at the front chest, 2.13 cm at the front waist and 1.96 cm across the upper back. Measurements use area-weighted distances from the shell triangle centres to the neutral UMA30_Body within 0.114 m of centre, from 1.427 to 1.560 m for the chest and back and 1.369 to 1.427 m for the waist.

Each coat uses eight four-joint chains. A owns the complete tail rig independently of the trousers. B adds four gravity-corrected sleeve anchors on the wearer's right. C binds the petal panels, piping and underskirt to the same chains. The long sleeve and skirts do not have hand collision, so fingers can sink into the fabric in seated poses.

Run [verify_meiji_marshal.csx](../../Tools/AnimeFemale/verify_meiji_marshal.csx) with Unity script eval in Creator Play Mode. It clicks the actual presets, checks both female bodies, assets, historical availability, icons, motion bindings and headgear fitting, then removes and restores both cap styles and A's breeches. Review Idle_Loop, Walk_Formal_Loop and Sitting_Idle_Loop in Library 1. Keep review captures in `AgentPreview/MeijiMarshal/`.
