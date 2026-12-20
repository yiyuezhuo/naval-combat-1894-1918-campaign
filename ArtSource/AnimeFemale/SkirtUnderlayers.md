# Anime Female skirt underlayers

In the Index Based Character Creator, select **Presets → Violet Cameo**, then **Library 1 → Death01**. Let the clip finish with the camera facing the feet. The previous preset paired Cameo Walking Dress with Cameo Braided Waves, Burgundy Rose Hat and Chestnut Lace-up Boots. The dress allowed a bottom underlayer, but the preset supplied none.

## Editing

Pair white and ivory socks or stockings with [Underwear White](../../Assets/ImportedWardrobe/Underwear/underwear_white_Recipe.asset). Use [Underwear Black](../../Assets/ImportedWardrobe/Underwear/underwear_black_Recipe.asset) for dark socks or bare legs. Both recipes use `BottomUnderlayer`, `underwear_purple_slot` and `underwear_neutral_overlay`. Check the sock recipe's fabric. British Redcoat's ivory knee socks and Japanese Sailor A's ink socks use the same mesh. Midnight Blue, Russian Admiral and Austrian General tights all use the full `MidnightBlueTights` mesh. Meiji Marshal A wears breeches under its coat tails.

| White | Black | Importer under `Assets/AnimeFemale/Editor` |
| --- | --- | --- |
| — | Sakura Hakama, Violet Cameo | PeriodWardrobeImporter |
| ROC Female Student | ROC Female | ROCElainaImporter |
| French Female Student, Maid | Magic School Female Student, England Female Student | SchoolMaidImporter |
| — | Japanese Schoolgirl, Sailor and Blazer variants | UniformFantasyImporter |
| G1, Ivory Nocturne | — | GalleryImporter, CSeriesImporter |
| British Redcoat B, B Red and B Navy | — | RedcoatImporter |
| Meiji Infantry Summer A and B | — | MeijiInfantryImporter |
| Japanese Sailor B | Japanese Sailor A | JapaneseSailorImporter |
| — | Russian Admiral A, Qing Admiral A | JapaneseAdmiralImporter |

The importers add [WhiteUnderlayer() or BlackUnderlayer()](../../Assets/AnimeFemale/Editor/AnimeFemaleImporter.cs) before deriving wardrobe names. For a preset-only repair in Edit Mode, replace the existing bottom in `UMAPreset.WardrobeRecipes` or append one if absent. Derive `Definition.Wardrobe` from the same ordered references and save the changed preset with `AssetDatabase.SaveAssetIfDirty`. This preserves the portrait, DNA, colors and current item names. Some original inputs, including `gallery.json` and `ivory_pair.json`, are absent in this checkout. The repair used the existing assets without regenerating the collections.

## Creator verification

1. Run **Tools → Wardrobe Release → Rebuild Original Pairings** and the [Edit Mode coverage check](../UMA/FitAndMotion.md#coverage-and-layering). The pairings stayed unchanged. The check flagged all 11 pale sock outfits before recoloring. All 62 motion recipes and 39 Anime Female skirt presets passed afterward. Commercial & Historical retained the white recipe, its dependencies and all 11 matching presets.
2. In Play Mode, select each Anime Female tile in **Presets** and wait for the avatar to finish rebuilding. All 40 played `Walk_Formal_Loop` with the expected rendered layer. The overlay tint matched white on 11 presets and black on 10. Another 18 wore full tights and one wore breeches. Both underlayer labels loaded the shared slot and overlay. In **Wardrobe → Lower underlayer**, French Female Student started with Underwear White selected. Switching to black, removing it and re-equipping white left the outfit intact.
3. Check Violet Cameo again at the end of `Death01`. The black layer was visible in the reported opening. Front, rear and both side samples of `Idle_Loop` and `Walk_Formal_Loop` showed the layer at the hems of the two Japanese school uniforms and the side openings of the ROC qipao. No breakthrough through closed panels was apparent in these samples. Extreme DNA and other poses remain untested.

Repeatedly changing outfits on one preview triggered UMA's warning above 600 bones. A fresh Violet Cameo had 188 bones both before and after equipping the layer. The color check used a fresh preview every nine presets and logged no warnings or errors. Review captures are local to `AgentPreview/SkirtUnderlayers/`.
