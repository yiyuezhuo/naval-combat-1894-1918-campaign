# From a wearable to a selectable preset

This guide describes the **Index Based Character Creator** project. Begin with its [scene](<../../Assets/Scenes/Index Based Character Creator.unity>) and [controller](../../Assets/Scenes/IndexBasedCharacterCreator/IndexCharacterCreator.cs). Older notes about the UMA sample creator and its hand-maintained body, hair and leg lists apply to that sample.

## Pick the smallest applicable workflow

| Input or change | Starting point | Preserve |
| --- | --- | --- |
| New combination of existing items | Inspect the source `UMAPreset`, its definition, wardrobe recipe references and icon. Copy the definition into a distinct preset and adjust only the intended DNA, colors and recipes. | The source preset and its shared assets |
| Existing mesh needs a palette or surface variant | Inspect the shared-slot path in [JapaneseAdmiralImporter](../../Assets/AnimeFemale/Editor/JapaneseAdmiralImporter.cs). Give the new appearance its own overlay and recipe where appropriate. | Mesh identity, UV layout, existing overlays and every consumer's address labels |
| Illustration or procedural series | [Meiji Marshal](../AnimeFemale/MeijiMarshal.md) shows extraction of reusable patterns, atlas painting, Blender generation, export and Unity import. [Army command](../Wardrobe/ArmyCommand/README.md) documents a data-driven historical batch. | The artist-editable source, pattern inputs, rig and any documented manual adjustments |
| An existing Blender garment or new GLB | Read its [wardrobe record](../Wardrobe/) and the matching exporter. US Girl Dual (predecessor) demonstrates separating a standalone garment from a reference character. | Geometry intended for extraction, UV seams, detached trim, normals, material boundaries and visible openings |
| Thumbnail or display name only | Trace the recipe or preset to its referenced texture or name. Change it in place. | Texture GUID, recipe identity, addressing, saved appearance references and unrelated variants |

## Work from editable sources

1. Check Git status and the real Editor state. Follow [the project workflow](../../AGENTS.md). Record the user's active scene, preview appearance, tab, camera, library and clip if you will change them. Keep unsaved scene work safe. Some importers save the Creator scene or call `AssetDatabase.SaveAssets()`.
2. Find the current source, template and generation dependencies. Use [ArtSource/AnimeFemale](../AnimeFemale/) with [Tools/AnimeFemale](../../Tools/AnimeFemale/) for many illustrated collections. Historical batches and imported garments also use [Tools/Wardrobe](../../Tools/Wardrobe/), [ArtSource/Wardrobe](../Wardrobe/) and [ImportedWardrobe](../../Assets/ImportedWardrobe/). Read the specific asset record before using a script.
3. For a GLB, inspect each object and spatial component before selecting faces. Check hidden selections in supplied Blender files. If clothing and skin share geometry, document what was reconstructed. Fit to the correct neutral body and bind rig. Compare against stock clothing with similar ease using [fit measurements](FitAndMotion.md#measure-the-right-surface).
4. **Editing and regeneration are separate operations.** Export the existing edited `.blend` for a normal mesh change. Running a builder can replace hand edits. When rebuilding intentionally, preserve a recoverable copy and record required external inputs. Keep the builder in sync with durable procedural fixes. Check QA scripts for writes as well. The Shiona Skirt 2 record (predecessor) warns that its inspection action is saved into the blend. Check that the export step serializes the edited state without fitting it again.
5. For [the illustrated exporter](../../Tools/AnimeFemale/export.py), preserve `UMA_SlotBinding.json`, the `Atlas`, `FaceSpace` and `Neck` UV layers, vertex group names and any `UMA_OuterPrefix`. Its JSON uses (−Blender X, Blender Y, Blender Z) with reversed winding. Confirm each other exporter's convention independently. Check finite values, triangle index bounds, known bone IDs, normalized weights, seams and any blend shapes before import. JSON in `.artifacts/` is intermediate data.

## Saved appearance recovery

In the Creator, copy an appearance and replace its hair recipe in the `W:` line with `MissingHair_Wardrobe`. Paste the result. Check that the status names the missing recipe and replacement after generation, the inspector is enabled, and copying then reloading the result clears the warning. Repeat with a missing stocking and a valid hairstyle. Check that only the stocking disappears. For a campaign officer, **Cancel** must keep the original appearance, including any unavailable recipe IDs.

Unity 6000.7.1f1 Play Mode verification covered four campaign appearances with missing items. Three Anime Female previews used Side-parted bob, and one Human Female preview kept the original bun. Export and reload retained the available wardrobe, DNA and color values. Additional checks covered an existing hair recipe, an empty hair slot, multiple missing IDs, an aliased hairpin, conflicting headwear requirements, an unknown race, malformed input and an incomplete content pack preset.

## Integration and release

**Resolve identities first.** A display name, recipe ID, slot ID, overlay ID, source filename and preset name can all differ. Follow [renaming and aliases](../../Assets/ImportedWardrobe/Runtime/WardrobeRecipeNames.cs), then inspect the recipe's packed slots and overlays. A historical key such as `HeroFootwear` can be a clue to the source. Its current slot ID must be read from the project.

**Import in Edit Mode.** Use the collection's Editor importer. The [shared importer](../../Assets/AnimeFemale/Editor/AnimeFemaleImporter.cs) builds or updates `SlotDataAsset`, `OverlayDataAsset`, `UMAMaterial` and `UMAWardrobeRecipe`. Check slot categories, compatible races, event hooks, material references and [coverage](FitAndMotion.md#coverage-and-layering). Reimport into the same GUIDs. Repeating the import should leave one copy of each recipe, label, event and suppression entry.

**Publish the dependencies.** In the Addressables path, [SaveUniformEntries](../../Assets/AnimeFemale/Editor/MeijiInfantryImporter.cs) adds the recipe ID to its slot and overlay in `UMA_SharedItems`, retaining other labels including `UMA_Base` and `UMA_Default`. Check the actual path used by the series. Preserve every existing consumer of a shared mesh. The UMA index and Addressables group are separate pieces of state. Compare the index before and after by identity and content. Investigate unrelated missing entries, duplicate entries, empty rows and broad reorderings. Avoid hard-coded counts or offsets from a prior run. Use the Editor APIs for repairs.

**Publish the preset.** Keep the `UMAPreset` definition, `WardrobeRecipes` and portrait consistent. The [Meiji importer](../../Assets/AnimeFemale/Editor/MeijiMarshalImporter.cs) calls `RegisterPreset` on the Creator scene. A new asset alone can be absent from **Presets**. The authoring scene references presets directly. The [player loader](../../Assets/Scenes/IndexBasedCharacterCreator/AppearancePacks.cs) resolves exported records by GUID and uses the scene's icons. Check mod or file overrides if two appearances have the same name.

**Rebuild preferred pairings** after changing built-in outfits, preset references or recipe slots. Run **Tools → Wardrobe Release → Rebuild Original Pairings** outside Play Mode. Review and include the regenerated [Originals.json](../../Assets/StreamingAssets/Appearances/Originals.json) when it changes. A preset supplies preferred Chest/Legs and Hair/Helmet matches. A missing slot adds no preference. The [exporter](../../Assets/Scenes/IndexBasedCharacterCreator/Editor/WardrobeReleaseBuild.cs) derives these from Creator dependencies. Avoid manually editing the generated list.

**Keep preferences, eligibility and release separate.** See [the content guide](../../Tools/Content/README.md#wardrobe-compatibility) before editing [compatibility.json](../../Assets/StreamingAssets/Appearances/compatibility.json) or [random.json](../../Assets/StreamingAssets/Appearances/random.json). Check the actual hem before assigning cuts such as `SkirtTunic`, `UniformPleats` or `BeltedPleats`. Use exact recipe IDs for pair overrides. UMA suppression still takes priority. A preferred match may also be drawn by the ordinary pool. Its configured preference chance is not its final probability.

| Release mode | Asset labels excluded by the [release plan](../../Assets/Scenes/IndexBasedCharacterCreator/Editor/WardrobeReleasePlan.cs) |
| --- | --- |
| Open-source | `deprecated` |
| Commercial | `deprecated`, `non-commercial` |
| Commercial & Historical | `deprecated`, `non-commercial`, `non-historically` |

Use **Tools → Wardrobe Release → Preview exclusions** to inspect the active mode. Check retained recipes for excluded dependencies. [Release processing](../../Assets/Scenes/IndexBasedCharacterCreator/Editor/WardrobeReleaseBuild.cs) exports `Appearances/BuiltIn.json` and filters the **output copies** of the appearance files. Keep all UMA examples in the Editor. Check the [migration inventory](../../MIGRATION.md) before adding custom authoring data to the repository. Fresh checkouts default to Commercial & Historical. Follow the project restriction on player builds for testing.

### Historical randomization

Open **Index Based Character Creator** in Edit Mode. Copy [verify_historical.csx](../../Tools/Wardrobe/verify_historical.csx) to an ignored scratch file with a `.cs` extension and run it through Unity CLI script eval. Use the built-in packs. The test matches the complete clothing set against the scene presets, compares serialized colors and checks hairstyles, repeated seeds, random state, empty exclusions and ordinary randomization. Seeds 0–999 covered all six outfit categories and seven iris colors on each model. Human Male produced 70 distinct clothing sets, Human Female and Anime Female each produced 71.

With **Include Non-historically** off and all models enabled, the campaign generator matched the Creator for seeds 0–299. To check recruitment, use a fresh test state and disable predefined appearances. For each model, reset the campaign random state to the same value before calling `AddOfficer` for Japan in 1894 (naval background), China in 1900 (army) and Germany in 1917 (politics). All three produced identical serialized appearances for each of 50 starting states per model. Enabling predefined appearances preserved the supplied appearance. Switching on **Include Non-historically** restored ordinary generation on the same generator.

In Play Mode, open **Edit Appearance → Presets → Randomize appearance (Historically)**. Try four draws on each model. Check that each avatar finishes building with clothing and footwear, and that the selected model stays the same. Wait for the idle pose and skirt dynamics to settle before inspecting hair and accessories.

The earlier Commercial & Historical catalog simulation retained 132 of 147 presets. Using the exported definitions and release exclusions matched the authoring generator for seeds 0–99 on each model. No player build is needed for these checks.

### Packed wardrobe verification

Use the Addressables Groups window in Edit Mode. Enable build reporting and build **Wardrobe release (packed)** for the active desktop target. Run the [bundle check](../../Tools/Content/VerifyWardrobeBundles.cs) from the project root with the Editor still in Edit Mode.

```sh
unity command script run --project-path . --file Tools/Content/VerifyWardrobeBundles.cs --entry VerifyWardrobeBundles.Main
```

The check opens the latest layout, rejects repeated implicit wardrobe textures, loads the local-material overlays from the built bundles and resolves their material names against the restored index. It checks shared texture object identity, including alpha masks. For cache regressions, repeat after using the Creator in Play Mode. Compare the bundle names, sizes, original addresses and labels. Check that the authoring group, index and overlay files have been restored.

With Unity 6000.6.5f1 and Addressables 2.11.2 on Windows, the December 2026 **Commercial & Historical** build went from 59 duplicated assets to 9 and from 26 duplicated textures to zero. The sum of compressed bundle files changed from 583.87 to 496.16 MiB. Rebuilding after Play Mode produced the same build result hash, filenames, sizes and CRCs for all 1,868 bundles. All existing addresses and labels were preserved.

The check resolved 13 materials across 86 overlays and 48 references to 14 shared textures. Five face overlays loaded from the packed catalog shared one Kyudo face mask. A separate Creator check in Asset Database mode regenerated Human Female with Kyudo, Gallery Scarlet and White High Priest faces and Bob/Bun hair, Human Male with a trimmed beard, and Anime Female with the default outfit. These checks used the Editor only.

## Final checks in Unity

- Use the actual **Presets** button, then **Wardrobe**. Check the race, visible item labels and thumbnails. For new items, verify that loading each recipe label resolves the expected slot and overlay. Inspect the final renderer. A successful asset load alone says nothing about fit.
- Use a portrait showing the finished head and key accessories. Recent collections use 256 × 256 portraits. For item icons, frame the individual fitted piece without the body. [WardrobeThumbnailUtility](../../Assets/ImportedWardrobe/Editor/WardrobeThumbnailUtility.cs) normalizes the source and imported Sprite to 128 × 128 with mipmaps off. Preserve existing texture GUIDs. Recheck the icon on each supported race.
- Test removal, re-equipping and a different compatible combination. Check the applicable [pose cases](FitAndMotion.md#regression-cases) after the final rebuild. Inspect the active Console separately from historical log entries.
- Reuse the closest [Meiji Marshal](../../Tools/AnimeFemale/verify_meiji_marshal.csx), [admiral](../../Tools/AnimeFemale/verify_admiral.csx), [army command](../../Tools/Wardrobe/ArmyCommand/verify.csx) or [civilian](../../Tools/Wardrobe/Civilians/verify_society.csx) check. Inspect its hard-coded names and preconditions. These are collection-specific Editor scripts. If script eval expects a `.cs` file, copy the script to an ignored scratch path.
- Restore the preview and Editor state. Keep referenced icons in `Assets/`, diagnostic images in `AgentPreview/<task>/`, and the final evidence and limitations next to the editable source.
