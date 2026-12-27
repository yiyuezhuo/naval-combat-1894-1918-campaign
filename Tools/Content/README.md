# Desktop content packs

Open the character creator's Mods folder and copy [ExampleMod](ExampleMod) into it as a directory. Restart the game or re-enter Play Mode. Switch to English and look for “Randomize appearance (example pack)”. The example also reverses the battle playlist, adds a historical exclusion and changes one eyebrow weight. To disable it, set `enabled` to false and restart.

Each directory lives under `Application.persistentDataPath/Mods/`. Its `mod.json` has this shape.

```json
{ "id": "ExampleMod", "priority": 10, "enabled": true }
```

The ID must match the directory name. Enabled defaults to true and priority defaults to 0. The game loads the shipped files first, followed by enabled packs in ascending priority and then ordinal folder name. Later packs win. Use matching spelling and case, forward slashes and relative paths within a pack. Install only trusted content. Native UMA packs can still use `wardrobe.json` alone. If a pack contains both manifests, disabling it disables both parts. The existing wardrobe GUID and name conflict checks still apply.

## What to put in a pack

Mirror the layout under [Assets/StreamingAssets](../../Assets/StreamingAssets). Include only changed files. Whole files override earlier copies unless a merge is specified below.

| Path | Format and behavior |
| --- | --- |
| `Localization/NavalCombatStrings.zh-CN.xml` | Merge individual `<data name="..."><value>...</value></data>` entries inside `<root>`. English has no suffix. Other suffixes include `.ja-JP` and `.zh-TW`. Preserve format arguments such as `{0}`. |
| `Localization/Campaign3.xml` | Merge `<text en="..." zh-CN="..." />` entries inside `<campaign>` by English template and selected language. |
| `Campaign3/Council/` | Replace [the 3D war council](Council.md) with a complete `Scene.xml`, or override individual GLB models and PNG/JPG textures. |
| `NavalCombat/*.scen.xml` | A new file appears in the scenario list. Match an existing filename to replace a scenario. References resolve against the same layered naval directory, including `Leaders.xml`, `ShipClasses.xml`, `NamedShips.xml` and built-in portraits. The standalone shipyard still edits its original catalog. |
| `NavalCombat/ScenarioCatalog.json` | Optional metadata. Merge the `entries` array by scenario filename. Copy the structure of one existing record. |
| `Geography/` | Shared by both campaigns. Use a 4096 × 2048 PNG map. Keep port keys, order, CSV neighbors and binary regions consistent. The [chart tools](../Campaign) generate related data together. `HistoricalGeography.xml` determines opening states in a new campaign. |
| `Flags/` | Keep `HistoricalFlags.png` and `HistoricalFlagIndex.txt` in sync. List keys in atlas order, eight 128 × 64 cells per row. |
| `Music/playlist.json` | Replace the shuffled naval battle playlist with e.g. `{"tracks":["my-track.ogg","ravel-bolero.mp3"],"gain_db":[-6,-12]}`. Optional gains follow the same order as the tracks. Paths are relative to `Music/`. MP3, Ogg Vorbis and WAV are supported. An empty list disables battle music. |
| `Music/campaign.json` | Replace the shuffled playlist shared by the main menu, campaign and editors with e.g. `{"tracks":[{"file":"my-track.ogg","gain_db":-6}]}`. The same paths and formats apply. Optional gain in dB is applied at playback. An empty list disables this playlist. |
| `Appearances/Presets/` | Paste a Creator clipboard export into `My Officer.txt` or copy a saved `index-character-appearances.json` here. The file stem names a text preset. JSON uses `entries` containing `name` and `appearance`. Presets with matching names replace earlier ones. Others are appended. Within one folder filenames are processed in ordinal order. |
| `Appearances/random.json` | Overrides selected [randomization fields](../../Assets/StreamingAssets/Appearances/random.json). Each supplied array replaces that entire array. |
| `Appearances/compatibility.json` | Extends the [wardrobe pairing rules](../../Assets/StreamingAssets/Appearances/compatibility.json). Later packs override individual recipe IDs and pairs. |

## Wardrobe compatibility

Use exact UMA recipe IDs in `Appearances/compatibility.json`. Each array is optional in a mod. The game reads packs in load order and the last assignment for each key wins.

- `cuts` assigns one cut name to each entry in `recipes`.
- `cutPairs` sets `allow` for a pair of cut names in `chest` and `legs`. Unknown combinations are allowed.
- Use `SkirtTunic` for tunics shaped around the waist and hips of the `UniformPleats` skirts. Use `BeltedPleats` for a prominent buckle like the white Japanese sailor skirt's, which can poke through the hem. Wider skirts such as hakama use `FlaredSkirt`. Check the hem against the skirt before assigning a cut.
- `recipePairs` overrides a cut rule for two specific recipe IDs. An upper garment that suppresses the Legs slot in UMA still takes priority.
- `headwear` lists allowed `hair` recipe IDs for one `helmet`. Include the appropriate version for each race. Use an empty array to remove the restriction. If a build excludes every allowed hairstyle, the exporter sets `requireMatch` to `true` so the empty list blocks all hairstyles for that helmet.
- `originals` supplies the preferred `items` for a Chest or Hair recipe in `parent`. It replaces that parent's built-in preset matches. An empty list clears its preference. This lets a pack specify matching variants that have no built-in preset.

For example, a pack adding a long coat and a hairpin can supply just these entries.

```json
{
  "cuts": [{ "name": "LongCoat", "recipes": ["MyCoat_Wardrobe"] }],
  "headwear": [{ "helmet": "MyPin_Wardrobe", "hair": ["CloudBun_Wardrobe", "CloudBunAnime_Wardrobe"] }],
  "originals": [{ "parent": "MyCoat_Wardrobe", "items": ["MyTrousers_Wardrobe"] }]
}
```

Random outfits apply these rules even when **Show incompatible items** is enabled for manual editing. By default, changing a hairstyle removes incompatible headwear and changing a top removes incompatible bottoms. Loading an existing preset or saved appearance preserves its choices.

## Appearance details

For ordinary random outfits, `originalLegsChance` and `originalHelmetChance` in `Appearances/random.json` independently control the chance of choosing a matching bottom for the selected top and matching headwear for the selected hair. Both default to 0.5 and accept values from 0 to 1. Built-in presets supply distinct pairs of recipe IDs. Repeated pairs count once. Missing slots supply no preference.

Each draw uses only eligible items from its own pool. Race, release, historical and compatibility restrictions still apply. When matching items are available, the preferred draw uses their usual relative weights. The normal draw uses all eligible options, including the matches. With one match among two equally weighted items, a 0.5 setting gives the match a 75% total chance. If no match is available, the draw always uses the normal pool.

The corrected creator and campaign generators share these settings. Each eligible recipe has weight 1 unless listed in `recipeWeights`. Use integer weights from 0 to 100000. A zero weight excludes the recipe from corrected outfits. Skin weights give unlisted colors weight 0. `skipSocksChance` applies when a top suppresses legs. Human DNA limits range from 0 to 1. Anime Female keeps its UMA DNA profile. The standard UMA profile and uncorrected index draw use their own weights and respect wardrobe compatibility.

Anime Female uses the independent ranges in [AnimeFemaleRandomizer](../../Assets/AnimeFemale/AnimeFemaleRandomizer.asset) for continuous DNA. Equal minimum and maximum values fix a trait. During body or full appearance randomization, `animeMouthClosedChance` in `Appearances/random.json` gives the probability of a closed resting mouth (1). It defaults to 0.95. All other draws use an open mouth (0). Changing only clothes or colors preserves the mouth setting.

`excludeAnimeEyeStyles` lists exact `eyeStyle` choice names to omit when randomizing an Anime Female face or full appearance. The default skips Celeste, Quill, Poppy, Nocturne and Yuki. An empty array allows every style in the UMA profile, and excluding the entire range uses the default eye style. Manual selection, presets and saved characters keep their chosen eyes and mouth settings.

### Historical appearances

The Creator's **Randomize appearance (Historically)** button and newly generated officers with **Include Non-historically** off use the following fields in [random.json](../../Assets/StreamingAssets/Appearances/random.json). Each array supplied by a pack replaces that entire array. Predefined officer appearances still take priority when requested. Existing characters keep their saved appearances until edited.

- `historicalSkin`, `historicalHairColors` and `historicalEyes` list exact palette names. Human skin uses the existing relative weights within this selection. The illustrated model uses painted hair and can borrow natural iris tints from the human palette. `historicalHairTints` coordinates human brows and facial hair with hairstyles that have painted textures.
- `historicalStyles` lists allowed recipe IDs per model. Use `hair` for regular choices and `presetHair` for specific hairstyles that go with a template. The latter includes the Qing queue. A template with `keepHair` preserves the original hair or its equivalent for the selected model. An empty male hair slot on such a template stays empty, for example when the headgear includes a braid.
- `historicalOutfits` selects built-in presets by exact name. Recruitment, Edit Appearance and the standalone Creator draw uniformly from all compatible entries for the selected model. Country, year, background and duty have no effect on outfit selection. Older packs can omit `country`, `from` and `until`. The generator ignores those fields.
- `role` identifies the fit. `Navy`, `Army`, `Sailor` and `Infantry` have paired uniform cuts. `Formal` and `Civilian` use the preset's original cut. Include complete outfits for each supported model.
- The generator keeps clothing, footwear, underlayers, hats and accessories together. Military templates use the corresponding female recipes on both female models. A missing, incompatible or excluded garment disqualifies the whole template. The normal slot-skipping and preferred-pair rolls do not split up these outfits.
- `historicalExclude` adds recipe names to the existing non-historical list and `historicalInclude` removes names from it. A recipe still needs an eligible template or style entry. Neither setting can restore missing assets or override the preset's own NH label.

### Publishing presets

Unity authors continue editing UMAPreset assets and thumbnail references in the Creator scene. After changing built-in outfits, preset references or recipe slots, run **Tools > Wardrobe Release > Rebuild Original Pairings** outside Play mode. Check in the regenerated [Originals.json](../../Assets/StreamingAssets/Appearances/Originals.json) with the changes. Play mode and the player read these defaults before applying `compatibility.json` and mod overrides.

Player builds export `Appearances/BuiltIn.json` from the release's presets. After Unity copies StreamingAssets, the build filters the output copies of `Originals.json`, `compatibility.json` and `random.json` using the release's UMA recipe index. Each build starts from the complete files in [StreamingAssets/Appearances](../../Assets/StreamingAssets/Appearances). Original pairings survive whenever both items ship, even if their source preset is excluded. Cut names, cut-pair rules, prefixes and color weights remain unchanged. Mods can supply their own compatibility rules for additional outfits using the same relative path.

Use `Appearances/Presets/` for additions or named overrides. Keep saved games backed up before changing active content, especially geography and officer or recipe identifiers.


## Editor verification

With the current project open in Edit Mode, run the following command from the project root. The check reads the bundled content and example pack without installing a Mod.

```sh
unity command script run --project-path . --file Tools/Content/Verify.cs --entry VerifyContent.Main
```
