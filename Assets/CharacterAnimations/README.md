# Character animation handoff

## Import a Mixamo X Bot clip

1. Put the FBX in `Mixamo/` and let Unity generate a separate `.meta` file. In **Rig**, choose **Humanoid → Copy From Other Avatar**. Set **Source** to the Avatar sub-asset in [X Bot Reference.fbx](<Mixamo/X Bot Reference.fbx>). This unanimated skeleton defines the neutral pose. Creating a source Avatar for every clip can bake a pose such as standing on tiptoe into the reference pose. Use this workflow for files with the same X Bot skeleton.
2. Enable import under **Animation**. Check the take, frame range, English clip name and loop settings. The Creator dropdown displays the clip name. For a static pose, follow the [playable T-Pose settings](<Mixamo/X Bot@T-Pose.fbx.meta>). Check the running clip's root motion settings separately as described below. For X Bot files without a jaw bone, add the new FBX's project path to the list in [`UniversalAnimationImport.OnPostprocessAnimation`](Editor/UniversalAnimationImport.cs) and reimport to apply the existing `Jaw Close` curve.
3. Add the FBX's **AnimationClip sub-asset** to **Character Clip Settings.asset → Mixamo → Clips**. The Creator dropdown and runtime profile selection both use this list. To use native Foot IK as the existing X Bot clips do, add the same clip reference to `footIKClips` in [Character Clip Settings.asset](<Resources/Character Clip Settings.asset>). The [Creator](<../Scenes/Index Based Character Creator.unity>) explicitly enables Foot IK for previews. Check the list at runtime as well as in the preview. See the [shared player](Playback/CharacterClipPlayer.cs).
4. Enter Play Mode in the current Editor, select the new clip under **Mixamo**, then switch back to **T-Pose**. Confirm that the selected clip actually plays. Check the mouth, both feet and the Console. For combat clips, also trigger the corresponding action in the game, such as issuing a move order. Follow the [project workflow](../../AGENTS.md).

**Mixamo → T-Pose** is a playable comparison clip. [Library 1](UAL1_Standard.fbx) and [Library 2](UAL2_Standard.fbx) each have a comparison clip called `A_TPose`. Each library stores multiple clips in a single FBX. The clips already share that file's Avatar.

## Add a custom pose to the Creator

Add a Humanoid clip to **Custom → Clips** in [Character Clip Settings](<Resources/Character Clip Settings.asset>). The Creator shows **Custom** when the list has entries and plays the first clip by default when selected. [Hands Together - Gentle Tilt](<Hands Together - Gentle Tilt.anim>) is a static standing pose based on the Scarlet Acolyte reference. It includes head, finger and foot poses. Switch presets in the Creator to check the gap between the hands across body proportions.

## How playback selects the target Avatar

The male and female UMA race T-poses have been restored to their original state before project calibration. Both assets retain their GUIDs. **UMA Originals** in the Creator, unlisted clips and ordinary UMA playback use the character's own reference pose. See the [stock female pose](../UMA/UMA3/Races/TPose/UMA31_Human_Female.asset) and [stock male pose](../UMA/UMA3/Races/TPose/UMA31_Human_Male.asset).

**Library 1**, **Library 2**, **Mixamo** and **Custom** each have a clip list and references to male and female target T-poses in the [shared settings](<Resources/Character Clip Settings.asset>). All four initially point to the same validated pair of [external female](<Retargeting/External Human Female.asset>) and [external male](<Retargeting/External Human Male.asset>) poses. To tune one library independently, duplicate the relevant pose asset and point that library to the copy.

The player matches clips by asset reference, so it can distinguish the two `A_TPose` clips. The character's original reference pose determines which profile applies. Anime Female and Human Female 3.0 use the female profile. Races and custom overrides with a different reference pose keep their own pose.

**Switching cost.** The [shared player](Playback/CharacterClipPlayer.cs) selects the library by clip. During generation, UMA applies the instance T-pose, applies DNA and builds the Humanoid Avatar, in that order. Switching between stock and external target poses queues a skeleton refresh for that character. Once it finishes, the latest selected clip starts from the beginning. Clips that use the same target pose can switch immediately. An appearance rebuild resolves the profile again. The native Foot IK switch is independent of the library.

For fixed controllers such as harbor walking and officer inspection, call [`ConfigureController`](Playback/CharacterClipSettings.cs) when creating the character. This assumes all clips in the controller come from one external library. For new playback paths that mix stock and external clips, use `CharacterClipPlayer.Play` to switch profiles when selecting a clip.

## Diagnosing foot problems

1. **Check the source FBX.** Compare the source skeleton's neutral and animated poses at matching sample times. Use a top view for toe-in or toe-out and a side view for the heel, toe joint and toe tip. The source `Catwalk Idle` already lifts the heel while the line from toe joint to toe tip stays nearly horizontal.
2. **Isolate retargeting on the same barefoot character.** Hold race, DNA, clip and sample time constant for each comparison. Start with the three libraries' T-poses, then check `Female Standing Pose Pigeon Toed` and a complete `Rifle Run` stride, including stance and swing. Record the results with native Foot IK both on and off. If several libraries show the same neutral deviation, inspect the target Avatar's Foot and Toes mapping and neutral foot axes. If only one source file shows the problem, start with its Source Avatar and import settings.
3. **Keep the skeleton and pose fixed and change shoes.** Compare bare feet, ROC school shoes and the default Challenger boots. Record each foot separately. For bone direction, measure the horizontal angle from pelvis forward to the ankle-to-toe-joint vector. For the visible shoe direction, use the heel-to-tip vector of the skinned sole. For ground contact, measure heel, ball and toe-tip heights separately. If heel lift fails in just one pair, inspect its forefoot weights on Foot and ToeBase first.
4. **Retest through the actual playback paths.** In the Creator, check the same appearance and clip at a fixed normalized time and at playback speed. Check fidelity against the source skeleton and ground penetration on the skinned mesh. The current workflow uses native Unity Foot IK. The old per-clip IK compensation has been removed.

### Which asset to inspect

| Symptom | Project settings and checks |
| --- | --- |
| Bare feet turn outward at rest or the forefoot barely bends during heel lift | Check the actual clip on the Animator, the character's `GetTPose()` and the Animator Avatar's toe limits. The [external profiles](<Resources/Character Clip Settings.asset>) correct the foot axes and allow −80° to +50° of flexion and extension for both Toes. Stock UMA retains its original axes and default toe limits. |
| School shoe tips sink into the ground as the heels rise | The forefoot weights follow the location where the bare foot bends. Keep the [generator](../../Tools/AnimeFemale/build_roc_elaina.py), original Blender source in the predecessor and [Unity slot](../AnimeFemale/BlackSchoolStrapShoes_slot.asset) in sync. |
| Boot shafts pull away from the calves in a pigeon-toed stance | Elaina, England Female Student, Lily Seraph and Crimson Chapel use shafts centered on the neutral calves. Each cuff uses LegAdjust weights from its own side. Ankle weights interpolate from the nearest triangle on the neutral body. The sole retains its toe bend. Select these presets and **Mixamo → Female Standing Pose Pigeon Toed** in the Creator. From the side, check whether the calf breaks through the rear edge of the cuff. See [boot shaft fitting and skinning](../../Tools/AnimeFemale/boot_shafts.py). |
| Running loses its vertical bounce or drifts against board movement | [Rifle Run](<Mixamo/X Bot@Rifle Run.fbx.meta>) enables **Root Transform Position (Y) → Bake Into Pose** to retain vertical body motion. The player disables `applyRootMotion`. The caller controls displacement. |

### Editor regression results from separating the profiles

The original comparison used a barefoot Anime Female with identical DNA. Each clip was selected through the Creator dropdown. At the source frame rate, the test sampled character-local positions and rotations of the pelvis, both knees, both feet and both toes.

| Comparison | Clips / frames sampled | Result |
| --- | ---: | --- |
| Library 1, Library 2 and Mixamo against the same character before the split | 43 / 2,029, 43 / 2,240, 5 / 328 | Every sample matched for all seven bones, including the three neutral poses, the pigeon-toed stance, Catwalk Idle and Rifle Run. |
| UMA Originals against a separate UMA character with the same appearance, stock T-pose and matching Animator state | 11 / 1,167 | Maximum position difference below 0.003 mm and maximum rotation difference below 0.0004°. |

To recheck switching, take one character through **external → UMA Originals → external**. Wait for the UMA refresh before sampling. Check both male and female characters, wardrobe rebuilds and the clip selected in the dropdown. These regression results cover skeletal playback. Repeat the footwear comparison above to check ground penetration and upper deformation.
