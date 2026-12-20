# Asset licensing TODO for the public repository

This list covers the 8 Mixamo FBX files and 14 unresolved portraits at predecessor commit `08e76a10`. See the [third-party notices](THIRD_PARTY_NOTICES.md) for the wider inventory. Check off each item when its resolution is recorded.

## Mixamo — 1 reference skeleton and 7 animations

- [ ] Record the terms that apply to these downloads. Check permission to distribute the FBX files in a public Git repository separately from permission to use the animations in a game. See the [Mixamo FAQ](https://helpx.adobe.com/creative-cloud/faq/mixamo-faq.html) and [Adobe General Terms §3.6](https://www.adobe.com/legal/terms.html).
- [ ] If retaining the files, document the redistribution basis, credit Adobe Mixamo in the third-party notices and exclude these assets from the project code license. A license exclusion alone does not establish permission to redistribute the files.
- [ ] If permission remains unclear, keep the FBX files and their `.meta` files out of the public snapshot. Provide a working default animation library and document optional local import in the [animation handoff](Assets/CharacterAnimations/README.md).

Files in [Assets/CharacterAnimations/Mixamo](Assets/CharacterAnimations/Mixamo/)

| Purpose | FBX files |
| --- | --- |
| Shared source Avatar | `X Bot Reference.fbx` |
| Creator preview and idle clips | `Catwalk Idle.fbx`, `X Bot@Idle.fbx`, `X Bot@Injured Idle.fbx` |
| Poses | `X Bot@Female Standing Pose Cross Leg.fbx`, `X Bot@Female Standing Pose Pigeon Toed.fbx`, `X Bot@T-Pose.fbx` |
| Movement | `X Bot@Rifle Run.fbx` |

If the library becomes optional, check the Mixamo and Foot IK lists in [Character Clip Settings](<Assets/CharacterAnimations/Resources/Character Clip Settings.asset>), the [clip lookup](Assets/CharacterAnimations/Playback/CharacterClipSettings.cs) and the [importer](Assets/CharacterAnimations/Editor/UniversalAnimationImport.cs). The [Creator preview](Assets/Scenes/IndexBasedCharacterCreator/IndexCharacterCreator.cs) selects `Catwalk Idle` by name. Keep its library choices in sync with the [localized dropdown](Assets/Scenes/IndexBasedCharacterCreator/IndexCharacterLocalization.cs) when Mixamo is absent.

## Portraits — 9 IWM non-commercial sources

Each name links to the current source. Filenames are relative to [Pictures/Leaders](Assets/StreamingAssets/NavalCombat/Pictures/Leaders/). Check the [IWM Non-Commercial Licence](https://www.iwm.org.uk/sites/default/files/files/2020-03/IWM_Non-Comm-Licence_2020_.pdf) and any third-party rights before reusing the current files.

### Seven portraits located in 1916 publications

The printed portraits match the current images. Confirm the photographer's rights and applicable copyright terms for the intended release territories before using the scans. If cleared, extract the portrait from the independent scan and record the edition, page, credit and changes. Keep the current IWM attribution until the file has actually been replaced.

**The Great War**, volume 7, [page 459](https://archive.org/details/greatwar0007hwwi/page/459/mode/1up). The plate credits Heath, Lafayette and Russell & Son. Count rows from the top and columns from the left.

- [ ] [Arthur Cloudesley Shovel Hughes D'Aeth](https://livesofthefirstworldwar.iwm.org.uk/lifestory/6890125) — `Arthur_Cloudesley_Shovel_Hughes_D_Aeth.jpg`, row 3, column 1.
- [ ] [Charles Roper](https://livesofthefirstworldwar.iwm.org.uk/lifestory/6891852) — `Charles_Roper.jpg`, row 4, column 4.
- [ ] [Louis Charles Stirling Woollcombe](https://livesofthefirstworldwar.iwm.org.uk/lifestory/6901330) — `Louis_Charles_Stirling_Woollcombe.jpg`, row 2, column 2, captioned L. C. S. Woollcombe.
- [ ] [Maurice Woollcombe](https://livesofthefirstworldwar.iwm.org.uk/lifestory/6901532) — `Maurice_Woollcombe.jpg`, row 2, column 1, captioned M. Woollcombe.
- [ ] [Vivian Henry Gerald Bernard](https://livesofthefirstworldwar.iwm.org.uk/lifestory/6904982) — `Vivian_H_G_Bernard.jpg`, row 3, column 4.

**Other plates**

- [ ] [Edward Montgomery Phillpotts](https://livesofthefirstworldwar.iwm.org.uk/lifestory/6893357) — `Edward_Montgomery_Phillpotts.jpg`. [The Great War, volume 7, page 451](https://archive.org/details/greatwar0007hwwi/page/451/mode/1up), top row, second from left, HMS Warspite.
- [ ] [Herbert John Savill](https://livesofthefirstworldwar.iwm.org.uk/lifestory/6898159) — `Herbert_John_Savill.jpg`. [The War Illustrated Album de Luxe, volume 6, page 2153](https://archive.org/details/warillustratedal06hammuoft/page/2153/mode/1up), top row, second from left, HMS Hampshire.

### Two portraits without a confirmed public-domain replacement

- [ ] [Edward Francis Bruen](https://livesofthefirstworldwar.iwm.org.uk/lifestory/7663129) — `Edward_Francis_Bruen.jpg`. [Royal Museums Greenwich](https://www.rmg.co.uk/collections/objects/rmgc-object-1173570) catalogues a different 1917 photograph. Check availability and reuse rights. The [Wikipedia portrait](https://en.wikipedia.org/wiki/File:Edward_Francis_Bruen.jpg) has a non-free use rationale.
- [ ] [Stanley Venn Ellis](https://livesofthefirstworldwar.iwm.org.uk/lifestory/6904040) — `Stanley_Venn_Ellis.jpg`. The [Wikipedia file](https://en.wikipedia.org/wiki/File:Captain_Stanley_Venn_Ellis.jpeg) points back to the same IWM page. Check the biographical entry in De Ruvigny's Roll of Honour for a separately published portrait.

## Portraits — 5 Wikipedia fair-use files

The [source register](Assets/StreamingAssets/NavalCombat/Credits/LeaderPortraitSources.json) currently says `See original file page` for these five files. The linked pages give article-specific fair-use rationales. Find an independently reusable source, obtain permission or omit the image from the public repository.

- [ ] [Albert Percy Addison](https://en.wikipedia.org/wiki/File:Sir_Albert_Percy_Addison.jpg) — `RN_addison.jpg`
- [ ] [George Alexander Ballard](https://en.wikipedia.org/wiki/File:Admiral_George_Alexandra_Ballard.jpg) — `RN_ballard.jpg`
- [ ] [Cecil Frederick Dampier](https://en.wikipedia.org/wiki/File:Cecil_Frederick_Dampier_by_Walter_Stoneman_1918.jpg) — `RN_dampier.jpg`
- [ ] [Gerald Charles Dickens](https://en.wikipedia.org/wiki/File:GCDickens.jpg) — `RN_g-dickens.jpg`
- [ ] [John Donald Kelly](https://en.wikipedia.org/wiki/File:Admiral_Sir_John_Kelly.jpg) — `RN_j-kelly.jpg`

## Before the first public commit

- [ ] For each replacement, verify the sitter, keep the existing path and Unity GUID where possible, and update the source register by `leaderObjectId`. Include the source and download URLs, author, credit, rights basis, edits and retrieval date.
- [ ] For each omitted image, exclude the file and its `.meta`, remove the stale source entry and clear only the portrait path in [Leaders.xml](Assets/StreamingAssets/NavalCombat/Leaders.xml). Keep the leader and object ID. None of these 14 leaders has a preset `umaAppearance` at the baseline.
- [ ] In the Unity Editor, check Creator animation selection and playback, officer portraits, the no-photo state and the campaign's **Require a 2D portrait** filter. Verify every retained image path resolves and loads without private content.
- [ ] Review the staged public files and third-party notices against the recorded decisions. Check that excluded source files are absent even if the player build already filters them.
