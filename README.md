# Naval Combat 1894–1918 Campaign

A Unity strategy game with a world campaign, tactical naval battles, a ship class editor and an officer appearance editor.

**Publication status** — This development snapshot still contains assets under review. Read the [asset TODO](ASSET_LICENSE_TODO.md) and [third-party notices](THIRD_PARTY_NOTICES.md) before publishing any files or Git history. No repository-wide license has been granted here.

## Run in the Editor

1. Open this directory in Unity **6000.6.5f1**, the version in [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt). Let Unity resolve the [packages](Packages/manifest.json) and finish importing assets.
2. Open [MainMenu](Assets/Scenes/MainMenu.unity) and enter Play Mode. A fresh checkout includes the runtime content and UMA index. Blender and the predecessor project are optional.
3. Use the menu to start a campaign or open a naval scenario. For direct editing, open one of the scenes below in Edit Mode.

| Build index | Scene |
| --- | --- |
| 0 | [Main menu](Assets/Scenes/MainMenu.unity) |
| 1 | [Campaign](Assets/Campaign3/Scenes/CampaignPrototype3.unity) |
| 2 | [Naval combat](Assets/NavalCombat/Scenes/NavalCombat.unity) |
| 3 | [Ship class editor](Assets/NavalCombat/Scenes/ShipClassEditor.unity) |
| 4 | [Character creator](<Assets/Scenes/Index Based Character Creator.unity>) |

The application keeps its existing company and product names. Copies on the same computer may share saves, preferences and desktop mods.

## Wardrobe and release settings

The repository contains all of [UMA](Assets/UMA), including its sample scenes. Open those directly in the Editor. The five build scenes are listed in [EditorBuildSettings.asset](ProjectSettings/EditorBuildSettings.asset).

For a fresh checkout the default under **Tools → Wardrobe Release → Build Mode** is **Commercial & Historical**. It excludes items marked `deprecated`, `non-commercial` or `non-historically`, including tagged UMA items, and their exclusive dependencies. Run **Preview exclusions** to inspect the plan. The `WARDROBE_RELEASE=commercial-historical` environment setting takes precedence over the local menu selection. The menu's **Open-source** option only filters `deprecated`. These options control game content and do not grant licenses.

## Development

- [Naval combat and ship editing](Assets/NavalCombat/README.md)
- [Desktop mods](Tools/Content/README.md) and [example pack](Tools/Content/ExampleMod)
- [UMA authoring](ArtSource/UMA/README.md) and [animation playback](Assets/CharacterAnimations/README.md)
- [Migration record and checks](MIGRATION.md)

With the Editor open in Edit Mode, check the bundled content and example pack from the project root using the Unity CLI.

```sh
unity command script run --project-path . --file Tools/Content/Verify.cs --entry VerifyContent.Main
```

After Unity compiles the project, the naval tests can use the assemblies under `Library/ScriptAssemblies`. Run `dotnet test Tools/NavalCombat/Tests` with the .NET 10 SDK.
