# Qing Admiral

Find **Qing Admiral A**, **B**, **C** and **D** under **Index Based Character Creator → Presets**. The four Anime Female presets share amber eyes, blue-black hair with two plaits and a red Chinese knot, and the red crown and tassel from Liu Buchan's Chinese Navy Cap II. The separate jacket and the top of the B dress reinterpret his Chinese Navy Uniform II. On A, B and C the dark front facing has horizontal cord fastenings, gold buttons and curled cloud outlines. The narrow sleeves inside the wider half sleeves carry the red and gold cuff emblem.

| Preset | Chest | Legs | Socks | Feet | Extra |
| --- | --- | --- | --- | --- | --- |
| A | Frog Closure Jacket | Cloud Pleated Skirt | Black Over-Knee Socks | Black Lace Boots | Underwear Black |
| B | Embroidered Dress | Included | Sheer Black Tights | Riding Boots | — |
| C | Frog Closure Jacket | Mamian Skirt | Sheer Black Tights | Riding Boots | Crimson Lined Cape |
| D | Plum Blossom Qipao | Included | Sheer Black Tights | Black Buckled Shoes | — |

Seven clothing recipes fit both **Human Female 3.0** and **Anime Female**. The eighth recipe fits the Anime Female head. All eight have their own UMA slots, overlays, wardrobe thumbnails and Addressables labels. The hosiery and boots come from the Russian Admiral collection. The black underlayer comes from ImportedWardrobe. All four variations remain available with the historical filter enabled.

## Construction

The jacket ends high enough to work independently of either skirt. All four skirts use eight chains of four joints. A has twelve box pleats. B carries the facing from the bodice down to the hem, between two embroidered wave panels. C has undivided front and back doors and eight folded returns per side. The shorter lined cape fits over the half sleeves and has three chains along the back plus left and right reach shapes. The hair slot sets `QingAdmiralHairCape` when any of the three Admiral capes is worn and resets it on removal.

D borrows the fitted cut, curved right fastening and twin side vents from a Republican-era qipao. It keeps the Qing cap and embroidered sun cuffs. In **Wardrobe → Chest** the item is **Qing Admiral Plum Blossom Qipao**. The front and back share vertices through the hips. The two side seams open at z = 0.912 m and end at a 0.341 m hem on the neutral body. The split-dress solver moves the front and rear panels independently below the vents. On the front panel, fabric tile 10 carries the plum branch and the reverse samples ink tile 7. The dress has 37,332 triangles and 21,537 exported vertices.

## Editing and reimport

Open [QingAdmiral.blend](QingAdmiral.blend) and isolate the pieces in the Outliner. Preserve the armature, three UV layers and shape keys. From the project root, export the authored pieces and run **UMA → Import Qing Admiral Samples** in Edit Mode.

```powershell
blender -b ArtSource/AnimeFemale/QingAdmiral.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- QingAdmiralCap QingAdmiralHair QingAdmiralSkirt QingAdmiralTunic QingAdmiralDress QingAdmiralMamian QingAdmiralCape QingAdmiralQipao
```

For a full rebuild, first run **UMA → Export Qing Admiral Cap Source**. The following commands replace the maps and authored Blender file. Repeat the export and import steps above afterwards.

```powershell
python Tools/AnimeFemale/paint_qing_admiral.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_qing_admiral.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit checks

Area-weighted median distances in cm from the shell triangle centres to the nearest undeformed UMA30_Body surface in Blender. Sample |x| below 0.114 m, z from 1.427 to 1.560 m for chest and upper back, and 1.369 to 1.427 m for the front waist. Negative y faces forward. Exclude placket trim, sleeves and the belt.

| Piece | Chest | Front waist | Upper back |
| --- | ---: | ---: | ---: |
| A and C jacket | 1.38 | 2.07 | 1.93 |
| B dress | 1.36 | 2.10 | 1.95 |
| D qipao | 1.36 | 2.06 | 1.95 |
| Stock jacket_hive.001 | 1.46 | 1.89 | 2.03 |

On A and C the belt covers the overlap between the jacket and skirt. D has a continuous waist. On the neutral body the D skirt clears the legs below the hip. In the sitting loop the back panel can descend past the soles because the skirt solver has no seat or ground contact. Keep the torso, sleeve and hip masks on the recipes. Test standing, walking, sitting and forward reach on both female bodies. Deep bends and exaggerated body proportions can still bring the sleeves or long hair into contact with the cape.

Run [verify_admiral.csx](../../Tools/AnimeFemale/verify_admiral.csx) via Unity script eval in Creator Play Mode. For CLI versions requiring a .cs file, copy the script into `.artifacts/qingadm/verify.cs`. It checks all ten Admiral presets, the wardrobe labels, icons, compatibility and cape changes. Store review renders under `AgentPreview/QingAdmiral/` or `AgentPreview/QingAdmiralD/`. Only the four 256 px portraits and eight 128 px wardrobe thumbnails are used by the Creator.
