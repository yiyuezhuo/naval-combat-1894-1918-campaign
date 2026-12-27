# Character design and likeness

Choose the visual language before tuning DNA. Use the requested race when specified. The same human subject can support either a stylized interpretation or a portrait, with different criteria for a good result.

## Choose the starting head

| Intent | Starting point | What to check |
| --- | --- | --- |
| Illustrated character or a stylized period uniform | [Anime Female](<../../Assets/AnimeFemale/Anime Female.asset>), its [base head](../../Assets/AnimeFemale/AnimeBaseHead_slot.asset) and a nearby preset | Painted features, head-to-body ratio, hair mass, chin profile, neck seam and blink |
| Photographic female reference | Human Female 3.0. Compare the stock head with [Kyudo Archer](../../Assets/AnimeFemale/Editor/KyudoImporter.cs) and the Red High Priest adaptation (predecessor) | Lid shape, softer brow and nose planes, lip contact, skin texture, iris contrast and expression |
| Historical officer | Human Male 3.0. Use a portrait from the intended period where possible. | Distinctive facial proportions, age, hairline and whiskers with a common uniform and camera |

The old Shiona face and hair recipe (predecessor) documents a retired experiment. For a new illustrated hairstyle start with the current shared head and a standalone hair slot. A reusable head family with its own controls, expressions and wardrobe compatibility can justify a race. A single portrait refinement usually fits the existing race through DNA, a compatible head or a local modifier.

## Compare at controlled angles

1. Save the reference views and identify what each resolves. Match head scale, pitch, yaw, camera distance and expression. Compare a straight-on, level face before reading an oblique photograph as evidence for a permanent eye offset. Keep lighting and crop consistent across variants.
2. Remove the hat, hair and bulky collar for a diagnostic pass. Compare cheek width at eye level, the break below the cheek, jaw-to-chin transition, silhouette under the chin and visible neck length. Preserve a soft point in front without a projecting spike in profile. Check a low neckline and a high collar before changing neck length.
3. Inspect both ears. The front view should show a rim and some inner form. Check ear rotation, recess, lobe attachment, shading and color separation in three-quarter view. Hair can conceal an ear that reads as a flat tube when exposed. Test face width and head scale after a shared change.
4. Compare upper-lid weight, exposed iris, corner angle, eye spacing, gaze and highlights independently. Oversized irises, heavy upper lashes or coincident bright spots can make the gaze look fixed. Compare the resting mouth, lip color and width of the opening. Blink and play an animation to catch eyelid gaps or a jaw curve overriding the intended expression.
5. Restore the hair, neckline and hat. Compare the part, fringe shape, side locks, back volume and direction of ties. Record inferred rear details. Finish with a full-body comparison and a thumbnail-size view.

## Pick a control that matches the feature

- Use a continuous control for a shape with meaningful intermediate states. `lowerFaceTaper` changes the lower cheek-to-chin transition. Inspect both extremes and the neutral value on several presets before adjusting shared geometry.
- Use the single discrete `eyeStyle` choice for alternate painted eye treatments. Resolve values with [ShionaHeadControls.StyleValue](../../Assets/ImportedWardrobe/Runtime/ShionaHeadControls.cs). The enum spacing preserves existing values and can contain gaps. Avoid deriving values from list order. The retired `periodPortrait` and `vesperPortrait` sliders should stay retired.
- Keep eye color, shape and expression separate. Check control binding on character generation and [blink and mouth playback](../../Assets/ImportedWardrobe/Runtime/ShionaHeadExpressions.cs) after rebuild. A continuous `mouthClosed` control can have endpoint-only random draws. Read [CorrectedAppearance](../../Assets/Scenes/IndexBasedCharacterCreator/CorrectedAppearance.cs) and [AppearanceRules](../../Assets/Scenes/IndexBasedCharacterCreator/AppearanceRules.cs) for the actual draw path.
- For an individual likeness outside existing ranges, preserve the target UMA topology. In Red High Priest (predecessor), align the reference surface to the UMA head. Transfer the desired local changes while preserving vertex order, pinned joins, eye and mouth contact. Keep reference display offsets out of the exported deformation.

## Body and clothing compatibility

For these two female races, first test the same body garment against both. Most recent body items can share the fitted mesh. Verify the actual recipes, DNA deformation and masks on each race. Hair and head ornaments need separate attention. [Headwear fitting](../../Assets/ImportedWardrobe/Runtime/HeadwearFit.cs) can often cover both heads with a single selectable design.

When a figure seems too wide, compare the bare silhouette and the clothed silhouette from front and side. Isolate shoulder and rib-cage width, waist indentation, pelvis and thigh volume, then measure the garment's ease. A narrower waist alone can accentuate oversized hips. Check the belt, body, skirt and ornaments under the same DNA. A change to a shared head or body should leave unrelated presets recognizable.

After a URP upgrade, open a war council with a bare-handed Anime Female officer and compare the hands and neck with the face. On Unity 6000.7.1f1 with URP 17.7, the face rendered normally while the body turned magenta. The body shader reported an unknown `VertexPositionInputs` type. Including `Core.hlsl` before `Lighting.hlsl` in [ShionaSkinLighting.hlsl](../../Assets/ImportedWardrobe/ShionaHead/ShionaSkinLighting.hlsl) fixed all nine tested body shader variants in the D3D12 Editor.

## Randomization and persistence

- Inspect [AnimeFemaleRandomizer](../../Assets/AnimeFemale/AnimeFemaleRandomizer.asset) for the current ranges. Check [random.json](../../Assets/StreamingAssets/Appearances/random.json) and active overrides for exclusions and probabilities. Test a manual choice, a body draw, a clothing-only draw and a preset reload separately. Keep manual and saved choices intact when changing only random eligibility.
- The [campaign settings](../../Assets/Campaign3/Runtime/CampaignAppearanceSettings.cs) select among enabled races using the seed and current mask. Earlier discussions of a fixed male/female split describe an earlier design. Inspect the active generator before quoting a probability.
- A Creator preset and an officer's stored `umaAppearance` are separate records. When asked to synchronize them, compare the resulting race, DNA, colors and recipe IDs after loading the stored data. See [historical identities](HistoricalUniforms.md#keep-a-person-distinct-from-a-uniform).
