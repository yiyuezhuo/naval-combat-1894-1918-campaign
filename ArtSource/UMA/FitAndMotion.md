# Fitting and motion checks

Reproduce the reported defect on the same race, DNA, wardrobe combination, library, clip, normalized time and view. Save a baseline before changing the mesh. A front T-pose is useful for alignment. The side view, reverse stride and other poses reveal different failures.

## Isolate the cause

| What changes the result? | First check |
| --- | --- |
| The neutral body already has the same width or limb angle | Body proportions, reference pose, DNA and camera perspective |
| Only the neutral garment looks wrong | Pattern, scales, landmarks, fabric allowance, normals, UVs or unintended source geometry |
| The error begins when the skeleton moves | Parent bone, rest transforms, weight gradients, left/right assignment and detached trim |
| The problem appears only after an UMA rebuild | Slot IDs, masks, suppressed layers, listeners, vertex overrides and whether the runtime driver rebound |
| The leg disappears through a slit from an oblique angle | Hide masks and mesh boundaries. Compare with the mask temporarily disabled in a test instance. |
| Only one shoe or sock combination fails | Separate boot shaft fit, foot and toe weighting, sock coverage and the shoe's own body mask |
| Several shoes and bare feet fail identically | Check source animation and target retargeting using the [animation guide](../../Assets/CharacterAnimations/README.md) |

## Measure the right surface

Fit against the exact neutral body and rig. Locate the neck, chest, waist, hip, arm and foot landmarks on this model. Preserve matching positions at UV seams without welding distinct layers. Treat the inner body gap, spacing between clothing layers and room needed for motion as separate questions.

Compare like cuts on the same body. For a fitted dress bodice, try `dress_tennis_granit`. For a structured jacket, try `jacket_hive.001`. Compute nearest-body distances at triangle centers on the main fabric, weighted by face area. Report the median and preferably the 90th percentile by region, in cm. Record the coordinate frame, body state and region boundaries. Exclude bows, epaulettes, lapels, loose panels and hems from torso statistics. A nearest distance is unsigned. Inspect crossings, seam continuity, directional gaps and the animated result separately.

### Historical stock measurements

The 2026-11-14 audit used `UMA30_Body` with shape keys zeroed in `UMA_3.blend`. It sampled nondegenerate triangles across the garment submeshes, queried the nearest triangle on the body, sorted the distances and interpolated at 50% and 90% of cumulative area. Each cell below gives **median / P90 in cm**. The local report was `.artifacts/wardrobe/stock-fit-measurement.json`.

| Stock garment | Chest | Front waist and abdomen | Upper back | Lower back |
| --- | ---: | ---: | ---: | ---: |
| `sportswear_top_granit` | 0.57 / 2.48 | Too sparse (53 triangles) | 0.35 / 0.92 | 0.47 / 1.06 |
| `dress_tennis_granit` | 0.78 / 1.75 | 0.61 / 0.83 | 0.66 / 0.94 | 0.71 / 1.09 |
| `jacket_hive.001` | 1.46 / 3.42 | 1.89 / 3.45 | 2.03 / 3.57 | 4.07 / 5.91 |

The historical sampler used Blender coordinates in metres after negating slot X. It kept centers within 0.19 m of the midline. The lower band ran from Z > 1.15 to Z < 1.37 and the upper from Z ≥ 1.37 to Z < 1.60. Centers with Y < 0.025 counted as front. The remaining centers counted as back.

Use these figures to choose a comparator. Repeat the measurement on both meshes with the **same** boundaries before interpreting small differences. For instance, [Meiji Marshal](../AnimeFemale/MeijiMarshal.md) uses a narrower region within 0.114 m of the midline, with the waist and chest split at Z = 1.427. Its medians of 1.36, 2.13 and 1.96 cm for chest, front waist and upper back describe that particular jacket and sampling method.

## Hanging panels, skirts and sleeves

1. Inspect the neutral side profile, top attachment and where fabric first becomes free. A straight tabard should hang near the body while standing. If the entire front swings up with a small pelvis rotation, inspect its bone influences and driver before pulling vertices backward.
2. Distinguish a narrow front panel from the surrounding skirt. Assign dynamics to each part that needs to drape. Keep a coherent attachment at the belt. Ensure piping, lining, lace and embroidery follow the same surface. An isolated central chain will leave adjacent thigh-driven panels behind.
3. Inspect [VesperPanelSetup](../../Assets/AnimeFemale/VesperPanelSetup.cs) for the resolved slot and optional panel prefix, the importer's `CharacterCompleted` binding, [VesperPanelMotion](../../Assets/AnimeFemale/VesperPanelMotion.cs) for the actual bound bones and [OuterSkirtMotion](../../Assets/AnimeFemale/OuterSkirtMotion.cs) for the selected motion and clearance policy. Check the generated character after a clothing rebuild. A component can exist with no bound outer skirt.
4. Check [outer dress rigging](../../Tools/Wardrobe/WardrobeBatch/rig_outer_dresses.py) and the matching builder. Some Chapel outfits put the surrounding cloth on a companion skirt slot. Meiji Marshal A owns its tails independently of the breeches. B has four anchors on the wearer's right sleeve only. C shares eight four-joint chains across the petals and underskirt. Match the actual topology. See [the builder](../../Tools/AnimeFemale/build_meiji_marshal.py).
5. Watch the hem against both knees, heels and backs of the calves through a full stride. Look for a stretched center panel, reversed lining, trailing-side penetration and a rear hem that cuts through the foot. Check resting hands while sitting. Skirt and sleeve control does not guarantee hand collision.

## Coverage and layering

- `MeshHideAsset` hides indexed triangles of a specific target mesh. Verify the target slot, submesh and triangle correspondence after edits. Preserve visible upper thighs at slits and ankles at shoe openings. A body mask cannot remove an unrelated underwear or sock mesh.
- UMA3 legs span UDIM 1004 and the lower part of 1002. For long robes, [DressCoverage](../../Assets/AnimeFemale/Editor/PeriodCivilianImporter.cs) limits 1002 to the fitted area above local Z = 1.10 m, uses 1005 for sleeves and leaves 1004 intact. In Edit Mode, copy [verify_skirt_coverage.csx](../../Tools/AnimeFemale/verify_skirt_coverage.csx) to an ignored scratch path with a `.cs` extension and run it with Unity CLI script eval. It flags body triangles hidden below Z = 0.99 m by a garment with skirt motion. Inspect the upper hip separately and check the assembled outfit with its own footwear.
- `suppressWardrobeSlots` removes entire wardrobe categories. Use it when the category is truly replaced. Check what reappears when the garment is removed. A belt or short jacket can still require a compatible bottom.
- [FootwearCoverage](../../Assets/ImportedWardrobe/Runtime/FootwearCoverage.cs) projects a validated **shoe** mask on `UMA30_Body_UDIM1004` onto the active close-fitting sock in neutral space at rebuild. It skips sock slots with explicit masks and unsupported meshes. Using the combined body mask would also hide the part of the stocking above the boot. Check both bare legs and socks. If no usable shoe mask exists, fix the source fit or author targeted coverage.
- For a performance comparison, toggle `FootwearCoverage.Enabled` and rebuild the same outfit. Separate cold `Wardrobe.MapHosiery` work from `Wardrobe.FootwearCoverage` and total avatar generation. Restore the flag. See [the combination and timing test](../../Tools/AnimeFemale/verify_footwear_coverage.csx).
- [HeadwearFit](../../Assets/ImportedWardrobe/Runtime/HeadwearFit.cs) applies vertex overrides at runtime. Check its cap entry, hair-specific fit, crown adjustment and the importer's fit hook before making a second recipe. Test no hair, intended hair, a close crop and a high-volume style. Inspect the side and rear brim for daylight and strand penetration. Check removal and re-equipping.

### Hair under closed hats

In the Creator in Play Mode, equip `Hair_MessyPomp_Recipe` and `JapaneseInfantryHeadgearMale_Recipe` on Human Male 3.0. Use Cyan hair for contrast. Inspect the crown from above and the gold band in profile and from behind. Check the hair below the band, remove the cap, re-equip and swap to short hair. For a repeatable check, copy [verify_headwear.csx](../../Tools/Wardrobe/verify_headwear.csx) to an ignored scratch file with a `.cs` extension and run with Unity CLI script eval. It checks the kepi's clearance in bind space, the lower hair, repeated builds and two cases where hair must stay unchanged. It restores the preview definition.

In the Editor, Library 1 playback used `Idle_Loop` at headSize 0.5, `Idle_Talking_Loop` at 0.4 and `Jog_Fwd_Loop` at 0.6. After each rebuild, sample four frames five rendered frames apart. Use `SkinnedMeshRenderer.BakeMesh` and each slot's vertex offset with its base triangles. Count distinct hair triangles crossed by the kepi mesh, testing the edges of each mesh against the other's triangles. With the automatic fit disabled, 2,215 hair triangles crossed the hat in each sample. With it enabled the count was zero in all 12 samples. The exposed hair returned on removal and the fitted vertices matched exactly after re-equipping.

The four-view review covered 20 combinations on Human Male 3.0, Human Female 3.0 and Anime Female. Check the outer silhouette separately from interior contact. The Russian naval cap has an inner lining and the Chinese Navy Cap II tassel can still intersect Poofy hair. Tilted caps and open ornaments retain their own fit. Check new shapes with the intended hairstyle.

## Regression cases

Use the rows related to the change. Review at normal speed as well as at matched frames. Use **Library 1** for `A_TPose`, `Idle_Loop`, `Walk_Formal_Loop` and `Sitting_Idle_Loop` where available. Record the exact clip asset for any additional lying or reaching pose. Compare both sides of the stride.

| Case | Pose and view | What to look for |
| --- | --- | --- |
| [Meiji Komon](../Wardrobe/Civilians/README.md), Indigo Haori and Gored Skirt | Library 1 → `Death01` at the last frame from the feet, then walk, jog and sit | Continuous legs up to the hip, visible underlayer, front knee and rear heel clearance |
| Vesper (predecessor), Crimson Chapel and Rose Chapel (predecessor) | Idle, walk and a lying pose, profile and oblique views | Front panel hangs naturally, surrounding panels agree, slits show continuous skin or lining |
| Black Girl (predecessor) | Front and side at rest, walk and run | Width, forward bulge and thigh penetration between panels |
| White Wolf Dog (predecessor), High Priest White (predecessor), Licy (predecessor) | Wide stance, both walking phases and rear view | Slit edges move without widening the front cloth, no rear leg breakthrough |
| Valkyrie (predecessor) | Side and back, idle and arm movement | Cape sits near the upper back, hair clears it, lower feathers can move |
| England Female Student, Lily Seraph and Crimson Chapel | **Mixamo → Female Standing Pose Pigeon Toed**, side and rear | Cuffs follow calves. Also test heel lift and foot roll with the [boot fitting checks](../../Assets/CharacterAnimations/README.md#diagnosing-foot-problems). |
| Brown Laced Cuff Boots with Ivory Thigh High Stockings | Bare, with socks, change shoes, then remove shoes | No white toes through the sole, visible sock above the rim, no missing ankle or persistent mask |
| Anime Female with hair and headgear removed | Front, three-quarter and side close-ups | Chin transition, ear rim, neck length, skin seam and blink |
| [Meiji Marshal A, B and C](../AnimeFemale/MeijiMarshal.md) | Idle, walk, sit, remove helmet and swap A's bottom | Tail lining, right sleeve facing, cuff and hand clearance, both skirt layers and the small cap's contact |

## Repeat a camera comparison

In the Creator's unpaused Play Mode, select a preset and clip on the plain background. Wait for the character to finish rebuilding. From the project root, use [the capture script](../../Tools/AnimeFemale/review_wardrobe_pose.csx) with Unity CLI script eval. These example commands use PowerShell and a connected Editor.

```powershell
New-Item -ItemType Directory -Force -Path .artifacts/wardrobe-review | Out-Null
Copy-Item -LiteralPath Tools/AnimeFemale/review_wardrobe_pose.csx -Destination .artifacts/wardrobe-review/review.cs
unity command script eval -- --file .artifacts/wardrobe-review/review.cs
```

The script samples the active clip at normalized time 0.25. It records 0°, 35°, 90° and 180° views in one strip, then restores the previous playback speed and phase. For the opposite walking phase set `phase` to 0.75 in the scratch copy. It writes `views.png`, `pose.txt` and a Creator-compatible `appearance.txt` under a timestamped `AgentPreview/WardrobeReview/` folder. Reimport the appearance using the Creator clipboard, reselect the same library and clip and rerun after changes. Keep the two capture folders distinct. For extreme poses adjust the framing consistently in both runs. This test samples a pose. Motion, blinking and cloth settling still need live inspection.
