# UMA design decisions

Use this log to understand a choice before revisiting it. The links lead to the current implementation and checks. Keep IDs stable. If a decision changes, link the old and new entries and record the evidence that changed the choice. Individual asset revisions belong in the corresponding series record.

## D-001 — A shared illustrated head

The first Shiona experiment (predecessor) coupled a particular face to its hair. Swapping hair, tuning ears and changing expressions exposed the limits of that combination. Anime Female gives the shared illustrated head a race, its own controls and independently wearable hair. Reuse compatible female body garments across races. A photographic likeness can usually stay on Human Female. Before introducing a new race, identify what is incompatible across the proposed family of heads, expressions and wearables. [Check the uncovered head](CharacterDesign.md#compare-at-controlled-angles), then put the hair and collar back.

## D-002 — Separate choices from shape changes

Two portrait sliders made eye artwork look like a pair of independent continuous features. A single `eyeStyle` selection makes each choice explicit. In contrast, the lower cheek and chin change smoothly, so `lowerFaceTaper` is available beyond the Cameo and Sakura presets. Test intermediate shapes, eye selection, random generation and reload independently. [Check the control mapping](CharacterDesign.md#pick-a-control-that-matches-the-feature) before adding a style or migrating presets.

## D-003 — A hand slot is a wearable

A book on `Hands` could occupy a glove slot and follow the character into unrelated poses. C1, C2 and Azure Reader were corrected for this reason. Keep hand clothing available. Use a [pose prop](../../Assets/CharacterAnimations/Playback/CharacterClipSettings.cs) for an object specific to a clip, or equipment for gameplay. Confirm it disappears when switching actions and that changing gloves preserves the intended behavior.

## D-004 — Test a hanging panel away from the T-pose

Straightening Vesper's front in the rest mesh improved the T-pose but made the panel lift farther in idle and lying poses. On Licy, correcting only the center left the sides raised. On split skirts, following both thighs could stretch the front sideways. Use the [panel and outer skirt rig](FitAndMotion.md#hanging-panels-skirts-and-sleeves) for cloth that should hang independently. Decide which sections need separate control at the belt. Compare the neutral pose, idle, both strides, seated and reclining profiles before accepting a new clearance or weight change.

## D-005 — Preserve what an opening reveals

A front view can conceal a missing upper thigh behind a Chapel panel. Recheck from low and oblique angles while changing layers. Inspect the [target triangles and suppressed categories](FitAndMotion.md#coverage-and-layering) independently. Keep skin or lining continuous where the opening moves. Recheck the uncovered character after removal.

## D-006 — Let each shoe define its own coverage

Random footwear combinations exposed sock toes through closed boots. A separate authored mask for every shoe and stocking would multiply assets. Fixed coverage classes would also pressure future shoes to use existing cuts. [Runtime projection](../../Assets/ImportedWardrobe/Runtime/FootwearCoverage.cs) uses the shoe's validated body mask and respects explicit sock coverage. Recheck Brown Laced Cuff Boots with and without stockings and after switching to a lower shoe. A gap at the calf in a pigeon-toed stance calls for [an animation and skinning comparison](../../Assets/CharacterAnimations/README.md#diagnosing-foot-problems).

## D-007 — Fit headwear to the current hair

A race-specific Plumed Velvet Hat could float over a short bob because the original fit allowed room for an updo. Prefer one selectable design with a fit that responds to the active head and hair. Retain distinct designs when the silhouette genuinely changes. [Compare a bob, a chignon and removal](../Wardrobe/Civilians/README.md) on the same character before changing the permanent brim height.

## D-008 — Treat period suitability and distribution separately

The stylized military variants were intended for period play. A new skirt cut alone is no reason to exclude one. Conversely, the Ran Nanjou (predecessor) brief restricted the preset and dedicated items while keeping generic shared items reusable. Check each recipe and dependency against [both criteria](DesignPrinciples.md#two-separate-classification-decisions) and inspect the release exclusions. Preserve specific rights notes alongside the source.

## D-009 — Verify what the Creator offers

A new preset can exist on disk while the user still sees the old grid. Check the actual Creator scene, preset definition, dependencies and visible result. Once the outfit is registered, regenerate its original pairings. Those preferences, allowed combinations and release filtering have different effects. [Follow the integration checks](WardrobePipeline.md#integration-and-release) before editing a random pool to fix a missing preset.

## D-010 — Editor examples and historical builds

Keep the UMA example scenes and tagged UMA wardrobe items available in Edit Mode. The historical player inventory filters both custom and UMA labels. Restore the full UMA lookup tables after each release operation. Reimporting the serialized list alone left the in-memory wardrobe at 922 recipes instead of 973 during the migration check. See the [migration record](../../MIGRATION.md) for selection and verification details.

## D-011 — Give skirt presets a removable underlayer

Violet Cameo left the lower body uncovered when the skirt lifted in `Death01`. A preset replaces the whole wardrobe, so allowing the `BottomUnderlayer` slot alone cannot preserve what the previous character wore. For Anime Female skirts with bare legs, socks or separate stockings, include a compatible bottom in the preset and its importer. Full tights already cover the hips. Keep the leg meshes and the player's ability to change layers. See the [preset checks](../AnimeFemale/SkirtUnderlayers.md).

The requested color match uses white for white and ivory hosiery, including striped ivory knee socks. Dark socks and bare legs keep black. Set the default in the preset so changing socks manually leaves the player's underlayer choice intact.

## D-012 — Check coverage again under a different hem

The Meiji Marshal's tails cover the seat of the riding breeches. The shorter [US General A tunic](../AnimeFemale/USGeneral.md#fit-and-verification) exposed skin through the same mesh in the rear view. The leg mask targets UDIM1004 while the seat belongs to UDIM1002. Share the slot and keep the extra seat mask on the new breeches recipe. This preserves the fit of the earlier set and restores the body when the trousers come off. Check the rear view while walking and a side view while seated when reusing trousers under a new jacket.

## D-013 — Share textures and resolve local materials by name

Keep `UMA_SharedItems` on **Pack Separately** for on-demand loading. Count existing and release-only bundle roots when sharing a texture. Five independently addressable face overlays used to embed the same Kyudo face mask. A single GUID-based texture dependency lets them share it without adding UMA labels or requiring a unique texture name.

For a material supplied unambiguously by the local UMA index, pack its name on the overlay. UMA can repopulate the reference and cache the overlay name during preview. Normalize both fields on the staged copy before serialization. Keep direct dependencies for wardrobe materials that load from bundles. See [packed wardrobe verification](WardrobePipeline.md#packed-wardrobe-verification).

## D-014 — Open saved appearances after a wardrobe item disappears

The [Creator](../../Assets/Scenes/IndexBasedCharacterCreator/IndexCharacterCreator.cs) resolves recipe aliases before skipping missing items in a preview. A removed mod can return, so opening or cancelling an edit must leave the saved IDs intact. Applying or saving stores the visible outfit. Pack authors still need complete presets.

AA and BB appearance strings store recipe IDs without slot metadata. Only infer missing hair from a recognizable hair ID, and preserve an existing hairstyle or a deliberate bald choice. A replacement must fit the model and pass the retained headwear and suppression rules. If none qualifies, keep the headwear and leave the hair slot empty. See [recovery checks](WardrobePipeline.md#saved-appearance-recovery).

## D-015 — Fit hair after the hat has its final shape

Men's caps can have no slot fitting callback. Other hats change size for the wearer. [HeadwearFit](../../Assets/ImportedWardrobe/Runtime/HeadwearFit.cs) uses the UMAData `SlotProcessingBegun` event after all slot callbacks and before mesh combination. It reads the fitted hat and adjusts only active hair slots on this avatar. Hand-authored vertex overrides take precedence. Removing the item clears only the overrides owned by this fit on the next build.

Require coverage above both temples, the forehead and the back of the head. A centre check alone caught the Meiji Marshal's tilted cap and distorted the exposed ponytail. This rule applies to random and manually selected outfits in both game modes. See [hair under closed hats](FitAndMotion.md#hair-under-closed-hats).

## D-016 — Generate historical clothing from complete presets

An empty NH exclusion set is normal after release filtering. It must still use the [historical generator](../../Assets/Scenes/IndexBasedCharacterCreator/HistoricalAppearance.cs). Independent slot draws mixed a Chinese jacket, Japanese infantry cap and US officer trousers. A template keeps the actual clothing together, including deliberately shared shoes and trousers. The generated wearer gets separate facial DNA, skin, hair and eyes. Keep the three model choices and apply the matching uniform fit. See [historical settings](../../Tools/Content/README.md#historical-appearances).

Use the campaign year and serving country on a historical map. On random maps recruitment uses the leader's historical country if known. Recruitment happens before assignment, so use the leader's backgrounds then. Historical randomization during Edit Appearance uses the current duty and map country. The date ranges are selection rules for the available wardrobe. They do not establish a garment's precise service dates. When a country's uniform is unavailable, use a formal civilian outfit. See [verification](WardrobePipeline.md#historical-randomization).
