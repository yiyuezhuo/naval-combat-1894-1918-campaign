# Meiji Infantry

The four **Anime Female** presets in **Index Based Character Creator → Presets** are stylized adaptations of [Japanese Infantry 1894 and Japanese Infantry Summer c. 1894](../Wardrobe/EarlyInfantry/README.md). The historical presets remain separate. Select **Custom → Hand to Heart** for the comparison pose.

| Preset | Chest | Legs | Socks | Feet |
| --- | --- | --- | --- | --- |
| Meiji Infantry A | Navy, 10 cm drop | Navy box pleats | Midnight Blue Tights | Ankle boots |
| Meiji Infantry Summer A | Ivory, 6 cm drop | Ivory box pleats | Redcoat knee socks | Ankle boots |
| Meiji Infantry B | Navy, waist length | Navy hakama skirt, red knot | Midnight Blue Tights | Calf boots |
| Meiji Infantry Summer B | Ivory, waist length | Navy hakama skirt, blue knot | Redcoat knee socks | Calf boots |

Clothing and the removable **Meiji Star Cap** fit **Human Female 3.0** and **Anime Female**. The cap uses the naval head fitting callback. The **Meiji Dark Brown Bob** is specific to Anime Female. It pairs the G3 slot with the Poppy hair colour map. Both seasons use the same face and figure. Other hairstyles may protrude through the cap.

## Editable source

[MeijiInfantry.blend](MeijiInfantry.blend) contains the seven new skinned patterns. Isolate overlapping variants in the Outliner. The two fabric maps share a UV layout. The waist-length tunic and both skirts use alternate overlays for summer. The ankle boot overlay uses the Redcoat boot slot.

| Pattern | Triangles |
| --- | ---: |
| MeijiTunic / MeijiSummerTunic | 27,544 each |
| MeijiWaist | 25,680 |
| MeijiSkirt | 7,320 |
| MeijiHakama | 8,128 |
| MeijiTallBoots | 20,056 |
| MeijiKepi | 3,224 |

The A jackets measure their drop from the lower belt edge at centre front. Keep their `UMA_OuterPrefix` set to `MeijiSkirtOuter` to share motion with the pleats. Each skirt drives eight four-joint chains. The short skirt uses the seated knee turn. The long skirt carries the sash knot and leaves the lower folds free below the knee.

From the project root, export edits and then use **UMA → Import Meiji Infantry Samples** in Unity Edit Mode. Keep the British Redcoat and Gallery assets installed. The importer registers recipes, preserves the shared slot labels and updates the four preset references.

```powershell
blender -b ArtSource/AnimeFemale/MeijiInfantry.blend --python-exit-code 1 -P Tools/AnimeFemale/export.py -- MeijiSkirt MeijiHakama MeijiTunic MeijiSummerTunic MeijiWaist MeijiKepi MeijiTallBoots
```

Only run the following to reconstruct the fabric maps and replace the editable source. Export and import again afterwards.

```powershell
python Tools/AnimeFemale/paint_meiji.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/AnimeFemale/build_meiji.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Verification

In Play Mode in the Creator, run [verify_meiji.csx](../../Tools/AnimeFemale/verify_meiji.csx) with Unity Pipeline script eval. Check the four portraits and twelve thumbnails. The script loads each new label, toggles the cap and skirt, then checks the original G3 and Redcoat labels.

The jacket uses the [Redcoat fit check](BritishRedcoat.md#fit-checks). Median distances from the neutral UMA body to the jacket are 1.36 cm at the chest, 2.13 cm at the front waist and 1.98 cm at the upper back. Neither skirt intersects the neutral body in the triangle intersection check. The waistband tucks into the jacket and belt.

Check both body fits in **Walk_Formal_Loop** and **Sitting_Idle_Loop**, particularly the shoulder yoke, waistband, seat, and boot tops. The seated clip can place fingers inside the cloth. The skirt controller tracks the legs. Keep review captures in `AgentPreview/Meiji/` and only the referenced icons and textures under Assets.
