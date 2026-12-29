# GPT Girl

**Index Based Character Creator → Presets → GPT Girl** loads an Anime Female appearance based on the supplied front illustration `GPT_girl.png`. The source image stays outside the project. The face uses green Sakura eyes. The white collar, puff sleeves, green waist panel, gold pendants, hip bows, mint-backed flounces and stacked hem move with the dress. The two six-loop badges share a swatch. The reference leaves the back unseen, so the white folds continue around the rear between green side panels. The model groups the fine painted curls into wider locks.

| Item | Slot ID | Category | Races |
| --- | --- | --- | --- |
| Emerald Cascade Gown | GPTGirlGown | Chest | Anime Female and Human Female 3.0 |
| Long Mint Ringlets | GPTGirlHair | Hair | Anime Female |
| Emerald Knot Hair Ribbon | GPTGirlRibbon | Helmet | Anime Female |
| Ivory Ribbon Pumps | GPTGirlShoes | Feet | Anime Female and Human Female 3.0 |

Each slot has a corresponding `_Wardrobe` recipe and `_overlay` overlay. The gown suppresses Legs and TopUnderlayer. It keeps the white `underwear_white_Recipe` and the lower body. The ribbon sits on the wearer's right. The random headwear rule pairs it with these curls. The modern knot marks the ribbon and gown as fantasy pieces. The preset and those two recipes carry `non-historically` for the Commercial & Historical release plan.

## Reproduce an edit

1. Edit [GPTGirl.blend](GPTGirl.blend). Keep the neutral armature, the gown's eight four-joint skirt chains, the hair width shape key and the Atlas, FaceSpace and Neck UV layers. The Atlas and lining data select the pearl front and mint reverse. From the project root export the four objects.

   ```powershell
   blender -b ArtSource/AnimeFemale/GPTGirl.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- GPTGirlGown GPTGirlHair GPTGirlRibbon GPTGirlShoes
   ```

2. In Unity Edit Mode use **UMA → Import GPT Girl**. The [importer](../../Assets/AnimeFemale/Editor/GPTGirlImporter.cs) uses the JSON in `.artifacts/AnimeFemale/` and the maps in `Assets/AnimeFemale/`. It registers the preset in the Creator scene.
3. For new icons, use the portrait camera in Creator Play Mode with Studio, Library 1 and Idle_Loop at phase 0.15. Use the Render and Item functions from [the officer capture script](../../Tools/AnimeFemale/render_us_general.csx) in a scratch copy. Select only `GPT Girl` and filter recipes by the `GPTGirl` prefix. Write candidates to `AgentPreview/GPTGirl/`. For `GPTGirlPortrait.png` use 256 px, centre (-0.010, 1.521, 0), orthographic size 0.407, pitch 2° and yaw 166°. For the 128 px item images use the slot ID plus `Preview.png`. Pitch and yaw are 2° and 178° for the gown, 2° and 156° for the hair, 0° and 208° for the ribbon and 8° and 122° for the pumps. Check for blinks. Copy the approved PNGs to `Assets/AnimeFemale/` in Edit Mode and run the importer again.
4. Run **Tools → Wardrobe Release → Rebuild Original Pairings** and **Preview exclusions** in Edit Mode. Follow the [integration checks](../UMA/WardrobePipeline.md#integration-and-release), including a comparison of pre-existing serialized UMA rows and Addressables labels.

To rebuild the patterns from scratch, run these commands before step 1. This overwrites the two swatches and the editable Blender file. The paint script needs NumPy and Pillow. Supply the local UMA 3 neutral body as the final argument.

```powershell
python Tools/AnimeFemale/paint_gpt_girl.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_gpt_girl.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit and checks

- On the neutral rig, measure area-weighted median distances from the bodice triangle centres to UMA30_Body at |x| < 0.114 m and z between 1.448 and 1.560 m. Splitting at y = 0.015 m gave 1.77 cm at the chest and 2.32 cm at the back. The front apron to foundation median was 2.22 cm at |x| < 0.12 m, y < 0 and z between 0.60 and 0.91 m.
- Blender exported 82,150 triangles for the gown, 47,952 for the curls, 2,240 for the ribbon and 14,040 for the pumps. Positions, normals and UVs were finite. Each exported vertex had one to four normalized weights. The Blender source had no unpacked external image dependencies.
- In Unity 6000.7.1f1 Creator Play Mode the preset button loaded all four new slots, the white underlayer and the active skirt solver. Reviewed the front, profile, back and face in Idle_Loop, walking at phase 0.30 of Walk_Formal_Loop and sitting at phase 0.58 of Sitting_Idle_Loop. The hands can sink into the hip ribbons and lap while seated. Review renders stay in `AgentPreview/GPTGirl/`.
- [Skirt coverage](../../Tools/AnimeFemale/verify_skirt_coverage.csx) passed in Edit Mode for 65 motion recipes and 42 Anime Female skirt presets. The release preview excluded the preset, gown and ribbon in Commercial & Historical mode. The original 3,154 index records retained their content and order. The four pieces added 16 records. The saved files reference the preset once in the scene, the portrait, four wardrobe sprites and both Addressables entries for each piece.
- To retest wardrobe changes, run [verify_gpt_girl.csx](../../Tools/AnimeFemale/verify_gpt_girl.csx) with Unity Pipeline script eval from a scratch `.cs` copy in Creator Play Mode. It checks the portrait, the four item labels, slot and overlay loading, shoe and ribbon removal and replacement, and the applicable pieces on Human Female 3.0.
