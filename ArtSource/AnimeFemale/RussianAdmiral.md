# Russian Admiral

Find **Russian Admiral A**, **B** and **C** in **Index Based Character Creator → Presets**. These Anime Female designs adapt the Zinovy Rozhestvensky preset. They share the officer cap badge, gold shoulder boards, embroidered collar and cuffs, five buttons and a round belt clasp. All three use the same face, blue eyes, silver braids and burgundy hair ribbon.

| Preset | Chest | Legs | Socks | Feet | Hands | Shoulders |
| --- | --- | --- | --- | --- | --- | --- |
| A | Stand Collar Tunic | Box Pleat Skirt | Black Over-Knee Socks | Black Lace Boots | — | — |
| B | Officer Coat Dress | Included | Sheer Black Tights | Heeled Boots | White Gloves | — |
| C | Winter Coat Dress | Included | Sheer Black Tights | Riding Boots | White Gloves | Fur Collar Cape |

The twelve Russian Admiral wardrobe recipes and all three presets are available with the historical filter enabled. The silver braids fit the Anime Female head. The other eleven recipes also fit Human Female 3.0. The boots, heeled boots and tights use new overlays on the RedcoatBoots, AdmiralHeels and GalleryCamelliaHosiery slots. The tights simulate sheer fabric with opaque shading. B and C share the Japanese Admiral white gloves.

Each skirt uses eight chains of four joints. A's tunic hem shares the skirt chains. The cape uses three back chains of three joints and a reach corrective on each side. The hair slot applies `RussianAdmiralHairCape` when either Admiral cape is equipped and restores the close fit on removal. It has no dynamic collision solver. A turn, a deep seated pose or an arm behind the back can still bring strands into the collar or sleeve.

## Editing and reimport

Open [RussianAdmiral.blend](RussianAdmiral.blend) and isolate the desired pieces. Keep the armature, three UV layers, shape keys and the tunic's `UMA_OuterPrefix`. After editing, export from the project root and run **UMA → Import Russian Admiral Samples** in Edit Mode. The shared items require the existing Redcoat, Japanese Admiral and Gallery Camellia assets.

```powershell
blender -b ArtSource/AnimeFemale/RussianAdmiral.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- RussianAdmiralCap RussianAdmiralHair RussianAdmiralSkirt RussianAdmiralTunic RussianAdmiralDress RussianAdmiralWinterDress RussianAdmiralCape RussianAdmiralHosiery RussianAdmiralTallBoots
```

To regenerate the editable source from scratch, run **UMA → Export Russian Admiral Cap Source** first. The following commands replace the maps and Blender file. Then repeat the export and import steps above.

```powershell
python Tools/AnimeFemale/paint_russian_admiral.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_russian_admiral.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit and validation

Area-weighted median distances from the garment shell triangle centres to the nearest surface on the undeformed `UMA30_Body` in Blender, in cm. The samples use |x| below 0.114 m, z from 1.427 to 1.560 m for chest and back and 1.369 to 1.427 m for the front waist. Negative y faces forward.

| Piece | Chest | Front waist | Upper back |
| --- | ---: | ---: | ---: |
| A tunic | 1.34 | 2.13 | 1.90 |
| B coat dress | 1.36 | 2.13 | 1.96 |
| Stock jacket_hive.001 reference | 1.46 | 1.89 | 2.03 |

The tunic overlaps the skirt under the belt. Keep the upper-body, stocking and footwear coverage masks in the wardrobe recipes. Body geometry inside the sleeves and soles depends on these masks.

Run [verify_admiral.csx](../../Tools/AnimeFemale/verify_admiral.csx) via Unity script eval in Creator Play Mode. Copy to a temporary `.cs` file if the CLI requires that extension. It checks both Admiral series, the preset buttons, icons, historical filter, Addressables, equipment changes and cape fit. Inspect standing, reaching, Hand to Heart, Walk_Formal_Loop and Sitting_Idle_Loop on both female bodies. Extreme DNA combinations are untested. Keep review captures under `AgentPreview/RussianAdmiral/`. Only the referenced 256 px preset icons and 128 px wardrobe thumbnails belong in Assets alongside the maps.
