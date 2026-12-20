# Japanese Admiral

The three **Anime Female** presets adapt the high collar, dark cuff braid and peaked cap from the Japanese Navy Uniform II worn by the Togo Heihachiro preset. Find them in **Index Based Character Creator → Presets**. They share a face, low ponytail, fitted cap and Midnight Blue Tights.

| Preset | Chest | Legs | Feet | Hands | Shoulders |
| --- | --- | --- | --- | --- | --- |
| Japanese Admiral A | Stand Collar Tunic | Box Pleat Skirt | Black Lace Boots | — | — |
| Japanese Admiral B | Eight Panel Dress | Included | Heeled Boots | White Gloves | — |
| Japanese Admiral C | Eight Panel Dress | Included | Heeled Boots | White Gloves | Lined Cape |

The eight clothing recipes fit **Human Female 3.0** and **Anime Female**. The ponytail uses the Anime Female head. The cap retains the original badge UVs and uses the existing naval head fit. All nine recipes and three presets remain available with the historical filter enabled. The new short boots share the Redcoat slot with a separate overlay.

The tunic hem follows the skirt's eight four-joint chains. The dress uses a second set with its own rest clearance. The cape binds its shoulder panels to the upper body and uses three short chains across the back. Two reach shapes shift the opening away from a raised arm, driven by its direction relative to the chest. This setup provides limited motion. It has no cloth-to-hair or hand collision solver.

## Editing and reimport

Open [JapaneseAdmiral.blend](JapaneseAdmiral.blend) and isolate overlapping pieces in the Outliner. Keep the armature, the three UV layers, the reach shapes and the tunic's `UMA_OuterPrefix`. From the project root export the edited slots, then run **UMA → Import Japanese Admiral Samples** in Edit Mode.

```powershell
blender -b ArtSource/AnimeFemale/JapaneseAdmiral.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- AdmiralTunic AdmiralSkirt AdmiralDress AdmiralCape AdmiralGloves AdmiralCap AdmiralHair AdmiralHeels
```

To regenerate the source instead, first run **UMA → Export Japanese Admiral Cap Source**. The next commands overwrite the two maps and editable source. Run the export and import steps above afterwards.

```powershell
python Tools/AnimeFemale/paint_admiral.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_admiral.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Checks

Run [verify_admiral.csx](../../Tools/AnimeFemale/verify_admiral.csx) through Unity script eval in Creator Play Mode. For CLI versions that require a `.cs` extension, copy the script to `.artifacts/admiral/verify_admiral.cs` first. It checks preset buttons, thumbnails, the historical filter, the cape controller, removable pieces and Addressables including both previous boot recipes.

For visual checks, use **Custom → Hand to Heart**, **Walk_Formal_Loop** and **Sitting_Idle_Loop**. Check both arms when reaching forward. A large hair volume may overlap the cap or cape. Store review images under `AgentPreview/Admiral/`.
