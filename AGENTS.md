# Unity workflow

Work in this Unity project. If the Editor is in Play Mode when work begins, exit Play Mode before editing. Run verification in the Editor. Do not create temporary Unity projects or build a Windows player for testing.

When UI text or other user-facing strings are hardcoded instead of localized, write them in English.

Write all project documentation in English.

Save review-only images (screenshots, comparison sheets and renders) under `AgentPreview/<task>/` at the project root and keep them out of Git. Keep thumbnails, icons and textures referenced by Unity in `Assets/`.

For UMA presets, faces, clothing, uniform research or fitting, start with the [UMA handoff](ArtSource/UMA/README.md). Use the `uma-wardrobe` skill when available. Check [integration and release](ArtSource/UMA/WardrobePipeline.md#integration-and-release) for changes to built-in outfits. Keep reproduction steps and verification results with the editable source. Record decisions that affect other collections in the [decision log](ArtSource/UMA/DecisionLog.md).

For Mixamo X Bot imports, Creator and combat playback, or UMA foot-pose issues, see the [character animation handoff](Assets/CharacterAnimations/README.md).

For historical ship research, manual appearance, procedural ship layout or visual review, see the [ship appearance guide](Assets/NavalCombat/ShipAppearance.md) and [open review items](Assets/NavalCombat/ShipAppearanceReview.md).
