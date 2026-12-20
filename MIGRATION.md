# Migration record

The first commit is a standalone snapshot from the predecessor repository at `6f49044056bb2a5d2a40d17ba023f1e765e26f4c`. Older revision identifiers in the asset TODO refer to that repository. For history, use the corresponding path and that commit in the predecessor. Development continues here without a submodule, remote or dependency on the old checkout.

## What was carried over

- The five enabled scenes retain their original order and GUIDs. The old campaign prototypes, map experiments, stand-alone land battle, city and street scenes, sample template and earlier character creator are omitted. Campaign3 still declares a reference to `LandCombat.Core`.
- Selection includes dynamically loaded data, Resources, Addressables, the indexed wardrobes, appearance rules, localization, naval scenarios, music and geography. All 12 UMA scenes remain available for Editor use.
- The custom wardrobe filter removed 141 recipes and 67 presets tagged for exclusion, plus their exclusive meshes, materials, textures and other dependencies. Shared resources stay with the retained recipes. The built-in Creator now has 144 preset references. The UMA sample creator keeps its own items and drops references to 17 removed custom outfits.
- Historical source collections and shared generators are included where separable. Mixed source collections remain in the predecessor. The retained Blender files were checked separately for embedded excluded meshes and textures. Local file paths were removed or made relative. Optional source references and intermediate exports used by individual authoring scripts may need to be supplied locally. Some shared importers and notes still describe past collections.
- The Unity Cloud project link was cleared. The new checkout defaults to the historical release selection. Restoring a release also rebuilds UMA's in-memory lookups so the Editor sees its complete wardrobe immediately.

## Verification at migration

Unity 6000.6.5f1 opened all five game scenes in Play Mode. The Creator generated meshes for all three standard races. The UMA sample creator also generated a character. The sample creator and the ragdoll demo carry a pre-existing reference to the unavailable optional UMA Dismemberment component.

The release inventory was exercised in the Editor without creating a player. It reduced the wardrobe from 973 to 922 recipe names and restored 973 afterward. All 356 excluded paths in this snapshot were under UMA. The content check found 43 naval catalog entries. The tutorial, Ulsan and Jutland smoke simulations ran for 30 simulated seconds each and verified pause behavior.

The skirt coverage fix from predecessor commit `c6f04070` applies to 19 retained recipes. The [coverage check](Tools/AnimeFemale/verify_skirt_coverage.csx) passed for all 62 recipes with skirt motion in this checkout. The Creator loaded both Meiji Komon and the Edwardian blouse with Gored Skirt in Play Mode.

All seven campaign geography tests and all 270 .NET naval tests passed. The generated deckhouse test clears manual appearance overrides on its working copy of each ship. Brooklyn and Texas keep their hand-authored appearances in the catalog.

## Before publication

Resolve the [asset TODO](ASSET_LICENSE_TODO.md), complete the [third-party notices](THIRD_PARTY_NOTICES.md) and choose licenses for original contributions. This local root commit includes the files awaiting review. If any must be removed, publish from a newly reviewed snapshot or remove those files from every commit intended for publication. A later deletion leaves the original Git blobs in earlier commits.
