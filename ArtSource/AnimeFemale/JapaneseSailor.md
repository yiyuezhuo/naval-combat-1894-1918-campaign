# Japanese Sailor

**Index Based Character Creator → Presets** includes three Anime Female variations inspired by the Japanese Destroyer Sailor. All three use the same black bob, brown eyes, white cap with a plain dark band and a pair of swallowtail ribbons. There are no unit names or numbers. The Japanese Destroyer Sailor preset keeps its own historical cap.

| Preset | Chest | Legs | Socks | Feet |
| --- | --- | --- | --- | --- |
| Japanese Sailor A | Blouse | White Box Pleat Skirt | Ink Knee Socks | Black Lace Boots |
| Japanese Sailor B | Blouse | Navy Pleated Skirt | White School Knee Socks | Navy Strap Shoes |
| Japanese Sailor C | Day Dress | Included | Sheer Black Tights | Black Buckled Shoes |

The seven wearable pieces support Anime Female and Human Female 3.0. The Ink Bob is specific to Anime Female. A and B have interchangeable skirts and [removable underlayers](SkirtUnderlayers.md). A pairs black with ink socks and B pairs white with white socks. The cap uses HeadwearFit for Anime Female. Ink Knee Socks uses the RedcoatHosiery slot with its own fabric overlay, so the existing ankle boot mask works. B pairs White School Knee Socks with a navy strap shoe based on the ROC student last. The new upper closes at the heel, with a brass stud on the instep strap. The sock mask covers the toe and heel. Each new recipe has its own Addressables label and is available with the historical filter on.

## Pattern and motion

A and B share the same short white jumper. The front V and neckerchief conform to the chest mesh. A fitted yoke carries the two rows of braid from the front over the shoulders and around the back corners. The upper edge blends into the shoulder bones while the square back follows the spine. A has 12 box pleats, a brass buckle and navy edging. B has 18 narrower knife pleats with white stripes. C has a deeper waistband with two pairs of buttons and a wide navy hem. All three skirts use eight chains of four joints and the short-skirt settings in OuterSkirtMotion.

## Editing and import

Open [JapaneseSailor.blend](JapaneseSailor.blend) and keep the armature and UV layers intact. To regenerate the source file and maps from scratch, run the following from the project root. This overwrites manual edits in the Blender file.

```powershell
python Tools/AnimeFemale/paint_japanese_sailor.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_japanese_sailor.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

Export the seven meshes, then run **UMA → Import Japanese Sailor Samples** in Edit Mode.

```powershell
blender -b ArtSource/AnimeFemale/JapaneseSailor.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- JapaneseSailorBlouse JapaneseSailorSkirt JapaneseSailorNavySkirt JapaneseSailorDress JapaneseSailorBob JapaneseSailorCap JapaneseSailorShoes
```

Run [verify_japanese_sailor.csx](../../Tools/AnimeFemale/verify_japanese_sailor.csx) in Play Mode in the Creator scene after importing the icons. It checks preset buttons, wardrobe changes, thumbnails, historical eligibility, cap fitting and slot/overlay resolution for each label, including the original Redcoat hosiery and Black School Strap Shoes labels.

## Fit checks

Area-weighted median distances from the garment shell triangle centres to the nearest surface on the neutral UMA30_Body in Blender, in cm. Use |x| below 0.114 m with negative y facing forward. Sample chest and upper back at z 1.427–1.560 m and front waist at 1.369–1.427 m. Exclude the collar, sleeves and trim.

| Piece | Chest | Front waist | Upper back |
| --- | ---: | ---: | ---: |
| A and B blouse | 1.33 | 2.29 | 2.14 |
| C dress | 1.37 | 2.26 | 2.10 |
| Stock jacket_hive.001 | 1.46 | 1.89 | 2.03 |

Keep the torso, shoulder and hip masks from the matching Redcoat recipes enabled. Check both bodies in standing, forward reach, Hand to Heart, Walk_Formal_Loop and Sitting_Idle_Loop. When a hand moves behind the back, its sleeve can naturally obscure the outer edge of the rear collar. The short fringe and hat ribbons are fitted to the preset head. Other hair and extreme head or shoulder proportions need separate clearance checks. Review images belong in `AgentPreview/JapaneseSailor/`.
