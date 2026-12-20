# UMA character and wardrobe handoff

For this checkout, read the [migration record](../../MIGRATION.md) first. Examples from retired collections describe earlier work in the predecessor repository.

Start with the request, the affected asset and the row below. These notes carry design intent across sessions. The asset's own record gives its export steps. Current code, serialized references and tests establish what the project actually does. Follow [AGENTS.md](../../AGENTS.md) when driving Unity. A local `uma-wardrobe` skill can help, but everything here is usable from a clean checkout.

| Task | Start here | Working example |
| --- | --- | --- |
| Turn a picture or GLB into a preset | [Design principles](DesignPrinciples.md) and [wardrobe pipeline](WardrobePipeline.md) | [Meiji Infantry](../AnimeFemale/MeijiInfantry.md) and [naval officers](../Wardrobe/NavalOfficers/README.md) |
| Change a face, hair, eye style or body proportions | [Character design](CharacterDesign.md) | [illustrated hair](../AnimeFemale/Hairstyles.md) |
| Repair a garment, opening, boot, sock or hat | [Fit and motion](FitAndMotion.md) | [Civilian dress](../Wardrobe/Civilians/README.md), [foot animation](../../Assets/CharacterAnimations/README.md) |
| Research an officer or design a stylized uniform | [Historical uniforms](HistoricalUniforms.md) | [Army command](../Wardrobe/ArmyCommand/README.md), [Meiji Marshal](../AnimeFemale/MeijiMarshal.md) |
| Diagnose missing items, duplicate hats or bad random combinations | [Integration and release](WardrobePipeline.md#integration-and-release) | [Content pack and pairing rules](../../Tools/Content/README.md#wardrobe-compatibility) |
| Understand why an earlier approach changed | [Decision log](DecisionLog.md) | [Regression cases](FitAndMotion.md#regression-cases) |

## Find the current asset

1. Start from the name visible in **Index Based Character Creator → Presets** or **Wardrobe**. A preset can use several collections. Record the actual race, recipe IDs, wardrobe slots, mesh slots and overlays. Look up renamed items in [WardrobeRecipeNames](../../Assets/ImportedWardrobe/Runtime/WardrobeRecipeNames.cs) and verify the live references.
2. Find the matching record under [AnimeFemale](../AnimeFemale/) or [Wardrobe](../Wardrobe/). The first folder also contains some Human Female work. The second includes historical military and civilian series as well as imports. Check the author, exporter and importer before editing any generated file.
3. For a visual defect, save the initial appearance and reproduce it in the named pose and view before making changes. For a missing preset, inspect the scene and content path before rebuilding a mesh. The [Creator scene](<../../Assets/Scenes/Index Based Character Creator.unity>) is the integration target.

## Leave the next session enough evidence

Update the affected series record next to its editable source. Keep a brief entry for each independent decision. Add to the [decision log](DecisionLog.md) when a finding changes how another series should be made. Keep changing IDs, lists, numbers and defaults in their authoritative data files.

| Record | What a successor needs |
| --- | --- |
| Reference | Filename or stable source URL, creator or collection, depicted date if known, useful views, rights or attribution information and any user correction that takes priority |
| Interpretation | Features that establish identity, inferred back or side details, intentional exclusions, which rejected alternative failed and where |
| Reproduction | Editable file and objects, dependencies missing from Git, safe edit/export/import steps, any destructive regeneration step, reused assets and labels |
| Evidence | Race, DNA or reproducible preset, exact items, clip library and time, views, observed result, known limits and the next useful test |

Keep review-only images under `AgentPreview/<task>/` and scratch exports under an ignored working directory. An ignored path, a desktop file and a past chat attachment can disappear. Record the **decision and observable evidence** in Git. Keep original references separately when permitted. A local image link cannot be the only explanation of an approved design. [Meiji Marshal](HistoricalUniforms.md#one-uniform-three-silhouettes) illustrates how to preserve the brief in words.

## Reading older evidence

Older series notes may refer to the sample Creator, outputs under `.artifacts/wardrobe/` or a previous rig. Use them to recover the source and the reason for a change. Check later sections for follow-up work and verify the present importer and mesh. For example, Shiona Skirt 2 (predecessor) describes both the first fit and the later outer skirt chains.

The old local fit audit used `.artifacts/wardrobe/fit-audit/report.html`, `before.json` and `after.json`. Its last posterior hip adjustment still called for a visual recheck at the time. If revisiting that work, inspect the current rear silhouette in idle and both walking phases. The [stock measurement method](FitAndMotion.md#historical-stock-measurements) is recorded here for use without those caches.
