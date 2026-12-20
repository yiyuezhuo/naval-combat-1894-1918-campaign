# British Redcoat A and B

Two stylized alternatives to [British Home Infantry c. 1895](../Wardrobe/EarlyInfantry/README.md) for the Index Based Character Creator. All six presets use Anime Female, the same G3 bob, face and build, and no headgear. Choose **Custom → Hand to Heart** to compare them. The presets do not set playback or replace the historical soldier.

| Piece | Slot | Triangles | Used by |
| --- | --- | ---: | --- |
| Short tunic with buff belt and pouches | Chest | 27,744 | A |
| Long tunic with extended front edging | Chest | 28,624 | A Long |
| Waist-length tunic tucked into the belt | Chest | 25,880 | A Waist |
| Twelve box pleats and scarlet hem stripe | Legs | 7,320 | A |
| Panel dress with side gores, back bow and underskirt | Chest | 39,808 | B |
| Ivory knee socks with striped cuffs | Socks | 14,744 | B |
| Brown lace boots | Feet | 13,976 | Both |

A also uses Silver Camellia tights. All pieces fit both Anime Female and Human Female 3.0. The tunics leave Legs available. The dress suppresses Legs. Both skirts use eight chains with four joints each. When both knees rise the last segment turns down over the knees. The two redcoat skirt slots opt in to this behavior. Other outfits keep their original settings.

## Tunic lengths

**British Redcoat A** has a curved front hem 7.5 cm below the belt at the centre in the neutral source mesh. **British Redcoat A Long** extends the hem by 8 cm all around. **British Redcoat A Waist** ends 1 cm inside the belt, exposing the top of the pleated skirt. The belt, pouches, buttons and sleeves stay at the same height. Both new tops mask the covered waistband when worn with the period infantry trousers.

Keep the `UMA_OuterPrefix` property on `RedcoatTunicLong`. Its hem and piping follow the existing `RedcoatSkirtOuter` chains. The skirt drives the chains when equipped. Without it, the hem follows the hips. Keep cuffs outside the hem vertex range even where they share the same height.

## Dress colours

**British Redcoat B** has scarlet side panels on a navy skirt. **British Redcoat B Red** and **British Redcoat B Navy** use one colour for the skirt, hem stripe and back bow, with slightly deeper insets. All three keep the scarlet bodice, gold piping and ivory trim.

The three Chest recipes use the same `RedcoatDress` slot, skirt rig and fabric atlas. Keep the slot under all three wardrobe labels in Addressables. Each recipe loads its own overlay. The Red and Navy materials enable `_PANEL_TILES` and use `_PanelTiles.xy` for the main cloth and `.zw` for the insets. Tile coordinates start at the bottom left. In Blender the FaceSpace UV layer stores the lining flag in X and the panel mask in Y (0 unchanged, 1 main, 2 inset).

## Editing and export

Edit mesh and skinning in `BritishRedcoat.blend`. The two outfits overlap by design. Isolate the objects in the Outliner. Run from the project root with Blender on PATH.

```powershell
blender -b ArtSource/AnimeFemale/BritishRedcoat.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- RedcoatTunic RedcoatTunicLong RedcoatTunicWaist RedcoatSkirt RedcoatDress RedcoatBoots RedcoatHosiery
```

In Edit Mode run **UMA → Import British Redcoat Samples** with the G3 and Silver Camellia assets installed. The preset icons and nine item previews are in `Assets/AnimeFemale`. Preserve the existing GUIDs and recipe names. For new dependencies regenerate the UMA Global Library single group. Verify that each new wardrobe label loads both its slot and its overlay in UMA_SharedItems.

The following optional commands regenerate the material atlas and overwrite the editable Blender source. Export and import again after rebuilding.

```powershell
python Tools/AnimeFemale/paint_redcoat.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_redcoat.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit checks

Area-weighted median unsigned distances in cm from the main fabric triangle centers to neutral UMA30_Body in bind pose. Z is up and negative Y faces forward. Use absolute X below 0.114 m, chest and back at Z 1.427–1.560 m, and front waist at Z 1.369–1.427 m. Exclude trims, braces, sleeves, belt and skirt. The benchmark is the same neutral jacket used for Silver Camellia.

| Garment | Chest | Front waist | Upper back |
| --- | ---: | ---: | ---: |
| A, A Long and A Waist | 1.36 | 2.13 | 1.98 |
| B | 1.39 | 2.09 | 1.93 |
| UMA jacket_hive.001 | 1.46 | 1.89 | 2.03 |

Inspect the shoulder straps and rear jacket overlap during A_TPose and Walk_Formal_Loop. Verify the boot shafts over both pairs of socks and compare the A and B hems in Sitting_Idle_Loop. The seated animation places the hands close to the thighs and can partially bury the fingers in the skirt. The skirt controller only tracks the lower body.

