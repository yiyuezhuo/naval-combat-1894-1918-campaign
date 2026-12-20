# Design principles for UMA appearances

These are project preferences gathered from repeated reviews. A specific reference, correction or request can change them. See [the decision log](DecisionLog.md) for the failures behind them.

## Read the reference before choosing assets

- List the features that should survive a change in pose or viewpoint. Identify the silhouette, waist height, garment openings, head profile, hair mass and two or three high-contrast details visible at game scale. Recheck the full figure at Creator size before refining embroidery.
- Assign each source a role. A frontal illustration may settle colors and trim, a second view the back closure, and a GLB the side volume. A correction from the user takes priority over an error in a supplied image. For Scarlet Acolyte, the long front panel carries one continuous white cross and ends near the main hem. A lanyard and pendant need to pass around the neck.
- Check handedness from the wearer's perspective. A character's right is usually on the viewer's left in a frontal picture. Confirm with an asymmetric feature after export. A side view may reveal a complete bow or a hidden ribbon tail.
- Keep interpretable variants when comparison is the goal. State what is held constant, such as the face, uniform or pose. Change the requested variable. Keep existing variants until the user chooses to remove them.

## Shape and surface

Judge the front, profile and back together. In a neutral standing pose, let gravity establish the line of a hanging panel. Preserve deliberate bustle, bell, pleat and train volumes in their intended regions. If the front has become a wedge or the sides spread too far, compare the body alone, the neutral shell and the animated shell. A large uniform clearance can make a slim character look heavy. Follow [fit diagnosis](FitAndMotion.md) before changing the body.

Use the strongest marks where they explain construction or identity. Check tight stripes on bent knees, dotted fabric on curved sleeves, small medals, cap badges and piping at full-body size and in motion. Reduce contrast or density if the pattern shimmers, forms waves or becomes a solid pale patch. Preserve the characteristic color and placement. Check UV distortion and texture filtering before deciding to remove a historically significant pattern.

## Choose independently wearable parts

| Element | Project convention |
| --- | --- |
| Tunic and separate trousers or skirt | `Chest` and `Legs`. Verify the belt, hem and exposed waist with each intended bottom. |
| Integrated dress | Usually `Chest` with `Legs` suppressed if the dress replaces the bottom. Check each underlayer separately. A slit may expose skin, stockings or a visible lining. |
| Gloves, cuffs and props | `Hands` is for wearables such as gloves. Books, weapons and other held objects belong to a prop or equipment system. [Clip settings](../../Assets/CharacterAnimations/Playback/CharacterClipSettings.cs) support pose-specific props. |
| Hair, hat and ornaments | Keep hair exchangeable. Use `Hair` and a suitable accessory slot such as `Helmet` where independent removal makes sense. Test the uncovered head and the accessory with other hairstyles. |
| Hosiery and shoes | Use `Socks` and `Feet` independently. Give genuinely reusable pieces descriptive names such as Ivory Riding Breeches or Black Loafers. Check them outside the original ensemble. |

A preset is an authored combination. Wardrobe items also appear through manual selection, random generation and other presets. Start with existing compatible pieces for generic gloves, socks and shoes. Make a new part when the existing shape, texture, fit or release constraints would compromise the result. Distinguish a different material on a shared mesh from a genuinely different cut.

## Two separate classification decisions

**Period suitability.** The project uses `non-historically` primarily to exclude incompatible modern or fantasy outfits. Stylization of a period uniform alone does not disqualify it. Preserve the accepted military variants in the historical pool. State which details are invented in the [uniform record](HistoricalUniforms.md).

**Distribution.** Respect the requested `non-commercial` treatment of a preset and its dedicated parts. Check each shared dependency separately. Ran Nanjou (predecessor) retains both labels on the dedicated items and the original labels on shared items. A generic display name alone says nothing about permission to distribute an asset. Record uncertainty and preserve attribution. Verify actual exclusions in the [release plan](../../Assets/Scenes/IndexBasedCharacterCreator/Editor/WardrobeReleasePlan.cs).

## Review language

Explain what is visible, what caused it if established, what was changed and which cases were checked. Distinguish observed defects from possibilities. For a comparison, include the main remaining visual difference even when every technical test passes. A short front, side and motion comparison is more useful than a list of all adjusted vertices.
