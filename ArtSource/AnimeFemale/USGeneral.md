# US General A, B and C

In **Index Based Character Creator → Presets**, these three Anime Female appearances share an original officer with grey-blue eyes, chestnut hair gathered to one side and a butter-yellow bow. The [Army Command record](../Wardrobe/ArmyCommand/README.md) gives the John J. Pershing service uniform reference. The standing U.S. collar, four flapped pockets, single row of buttons, olive wool and leather belt carry across all three cuts. The strap runs from the wearer's left shoulder to the right hip. The four silver stars, coloured ribbon bar and eagle relief are simplified for the Creator's viewing distance. The skirt, map case, capelet and coat dress are design choices from the approved illustration. The historical male appearance keeps its own assets.

| Preset | Silhouette | Headgear | Footwear |
| --- | --- | --- | --- |
| A | Service tunic over olive breeches | Service cap with leather visor and gold eagle | Chestnut riding boots |
| B | Short jacket with map case, eight inverted pleats with two buff insets at the front | Service cap | Lace-up calf boots |
| C | Long coat dress under a removable ochre-lined cape | Four-dent campaign hat and cord | Dark brown field boots |

The case is attached to the jacket. The cape uses the Shoulders slot. Both skirt outfits have dark brown full tights covering the hips. The coat owns the Legs slot. All three have gloves. The ponytail belongs to Anime Female. The other thirteen recipes also support Human Female 3.0.

## Reproduce an edit

Open [USGeneral.blend](USGeneral.blend) for the eight original meshes. The file opens on the B pieces. Unhide the tunic, campaign hat and coat as needed. Preserve the armature, three UV layers, the jacket's `UMA_OuterPrefix` and the hair shape key. The B hem shares the skirt's eight four-joint chains. C owns a separate set. The [importer](../../Assets/AnimeFemale/Editor/USGeneralImporter.cs) makes the remaining six recipes with colour variants of the Meiji Marshal breeches, Admiral gloves and cape, Midnight Blue tights and two uses of the Russian Admiral tall boots.

1. From the project root export the edited meshes without regenerating the source.

   ```powershell
   blender -b ArtSource/AnimeFemale/USGeneral.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- USGeneralTunic USGeneralJacket USGeneralSkirt USGeneralCoat USGeneralCap USGeneralHat USGeneralHair USGeneralLaceBoots
   ```

2. In Unity Edit Mode use **UMA → Import US General Samples**. The importer reads the JSON in `.artifacts/AnimeFemale/` and the production PNGs from `Assets/AnimeFemale/`.
3. To refresh icons, open the Creator in Play Mode on Studio and Library 1 / Idle_Loop. Run [render_us_general.csx](../../Tools/AnimeFemale/render_us_general.csx) through Unity Pipeline script eval from a scratch copy with a `.cs` suffix. Inspect the 256 px portraits and 128 px item renders under `AgentPreview/PershingDesign/`. In Edit Mode copy the approved PNGs into `Assets/AnimeFemale/`, preserving existing meta files. Run the importer again.
4. Run **Tools → Wardrobe Release → Rebuild Original Pairings** and **Preview exclusions** in Edit Mode. Check [the release procedure](../UMA/WardrobePipeline.md#integration-and-release). Compare the serialized index with the on-disk baseline, including row order, temporary rows and labels on the five shared slots.

To regenerate the master from the procedural patterns, run the following before step 1. These commands overwrite the maps and Blender edits. The swatches use Python, NumPy, Pillow and Times New Roman Bold. Supply the local UMA 3 neutral body file as the last Blender argument.

```powershell
python Tools/AnimeFemale/paint_us_general.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_us_general.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Fit and verification

The table gives area-weighted median nearest-surface distances in cm from the main shell's triangle centres to neutral UMA30_Body. Sample |x| under 0.114 m and split front from back at y = 0.015 m. Use z from 1.427 to 1.560 m for chest and back, 1.369 to 1.427 m for the front waist. The [Austrian General](AustrianGeneral.md) tunic is the comparison for a similarly fitted jacket.

| Shell | Chest | Front waist | Upper back |
| --- | ---: | ---: | ---: |
| A | 1.34 | 2.11 | 1.92 |
| B | 1.39 | 2.10 | 1.96 |
| C | 1.36 | 2.13 | 1.96 |

The B skirt to jacket median spacing is 1.11 cm from z 1.215 to 1.260 m using the same method. The stock breeches' leg mask left skin visible below the short tunic at the rear. The US breeches add a local UDIM1002 seat mask. The Army Command visor showed hair through its band on Human Female with Hair_Bob. Both new hats use the officer cap fit and leave the original headgear untouched.

- Blender 5.3.1 exported eight meshes. Each had finite positions, normals and UVs, valid triangle indices and one to four normalized weights per vertex.
- In Unity 6000.6.5f1, [verify_us_general.csx](../../Tools/AnimeFemale/verify_us_general.csx) passed all six outfit and race combinations in Creator Play Mode, including preset button images, fourteen Addressables labels, slots and overlays, headwear fit, moving skirts and removal and replacement of hats, bottoms and cape. Run via a scratch `.cs` copy. The Commercial & Historical plan retained all three presets and their dependencies.
- [The coverage check](../../Tools/AnimeFemale/verify_skirt_coverage.csx) passed in Edit Mode for 64 skirt-motion recipes and 41 Anime Female skirt presets. Check the seat from behind in Idle_Loop and Walk_Formal_Loop and from the side in Sitting_Idle_Loop. The repaired seat stayed covered in those samples. B and C retained the full tights in Death01. In the seated pose the gloved fingers can sink slightly into the pocket flaps. These checks sample the supplied appearances and clips. They do not exhaust custom body settings or mixed wardrobes.
