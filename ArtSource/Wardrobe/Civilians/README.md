# Civilian dress

The first five presets are in **Index Based Character Creator → Presets**. See [Civilian society](Society.md) for the other eleven presets, sources and fitting checks. See [Civilian ports and hospital staff](Ports.md) for nine more regional and occupational looks. Dates identify the source or a period of interpretation. They do not determine campaign availability. The faces are fictional. No museum images are shipped. The original texture maps contain the weave, floral designs and tea utensils.

| Preset | Basis and interpretation |
| --- | --- |
| Lounge Suit 1897 | [Sargent's portrait of the Stokeses, 1897, FIT](https://fashionhistory.fitnyc.edu/1897-sargent-mr-stokes/) guides the flannel and rounded fronts. The warm stone check, wine tie, darker waistcoat and separate bowler are design choices. |
| Frock Coat 1890s | [FIT overview of the decade](https://fashionhistory.fitnyc.edu/1890-1899/) and [Nunn on the frock coat](https://www.victorianweb.org/art/costume/nunn18.html). A composite daytime ensemble with a dark double-breasted coat, subtly striped grey trousers and a top hat. Each leg wraps 20 stripes around the knee and calf with the UV seam at the inseam. |
| White Tie 1905 | [Maurice evening suit, France, 1905](https://www.metmuseum.org/art/collection/search/157032). Cutaway front, two rear tails, pale low waistcoat and a separate sculpted bow on the shirt front. |
| Meiji Komon (19th C.) | [Meiji kosode with a small repeat and tea utensils, The Met](https://www.metmuseum.org/art/collection/search/58811). The indigo ground has scattered bamboo leaves with a tea bowl and caddy at the hem. A copper-gold obi with a drum knot and a low chignon complete the outfit. The museum dates the piece to the 19th century. |
| Meiji Furisode (Early 20th C.) | [Meiji long-sleeved kimono, The Met](https://www.metmuseum.org/art/collection/search/61846). Ivory with warm shading, cherry blossom branches, blue hydrangeas, a high chignon and hanging pins. The red obi and its folded knot are interpretations. |

## Equipment

The three menswear presets use Human Male 3.0. The jackets include the shirt, waistcoat and neckwear in Chest. Legs and Helmet are separate. Human Female 3.0 and Anime Female share the female cut. The shoes come from the existing Russian Navy wardrobe.

Both Japanese presets use Human Female 3.0. The long robes use the Chest slot and suppress Legs and TopUnderlayer. They share the white tabi and red-strap zori. Human Female and Anime Female have separate hairstyles and share the hairpin recipes. Their 8 skirt chains and 4 sleeve supports per arm use VesperPanelMotion. The coats use ordinary skin weights. A deep stride can lift an edge of the frock coat or push out the front of the robe. The hems are raised for foot clearance.

## Shared headwear

[HeadwearFit](../../../Assets/ImportedWardrobe/Runtime/HeadwearFit.cs) adjusts each avatar's vertices in UMA bind space. Its [settings](../../../Assets/ImportedWardrobe/HeadwearFit.asset) preserve the military cap fit for unlisted slots. The 20 civilian hats and ornaments use one wardrobe recipe, slot, overlay and material per design. Human wearers use the source coordinates. Anime Female uses a scale and an offset around the common pivot. A matching hair recipe takes precedence over the slot default. Only hairstyles still have separate head meshes. The two thumbnail views belong to the same recipe. Old Anime headwear recipe IDs resolve through WardrobeRecipeNames.

Edit the human headwear mesh in the master blend. The exporters skip the earlier alternate headwear copies. Use the Unity Inspector to edit the fit by slot name. X is lateral, Y is depth and Z is vertical in metres. For a covered crown, brim X and Y give the slopes and brim Z gives the centre height. Crown X and Y give the inside radii and Z gives the height above the brim. Leave both vectors zero for open ornaments. The velvet hat, straw boater and service cap limit hair above that surface. This works for single-slot project hair named after its recipe stem. The override is local to the wearer and cleared on the next build.

In the creator, test Plumed Velvet Hat with Ran Nanjou Bob and Chestnut Rolled Chignon. Switch to the boater, the open diadem and no headwear on the same avatar. Confirm the original hair vertices return. The median unsigned distance from 80 inner brim points to the nearest hair triangle on the Ran Nanjou preview went from 38.3 to 2.4 mm for the short style and from 14.0 to 5.0 mm for the updo. Both checks use the same combined bind-space mesh convention and 0.951 head scale. This measures attachment at the brim. Inspect the sides and rear separately for clipping.

## Edit and export

The editable sources are `Tailoring.blend` and `Meiji.blend`. Tailoring uses display offsets that the exporter resets. Toggle the Meiji collections to edit one outfit or head fit at a time. Pack edited maps as PNG. Run at the repository root with Blender on PATH.

```powershell
blender -b ArtSource/Wardrobe/Civilians/Tailoring.blend --python-exit-code 1 -P Tools/Wardrobe/Civilians/export.py
blender -b ArtSource/Wardrobe/Civilians/Meiji.blend --python-exit-code 1 -P Tools/Wardrobe/Civilians/export_meiji.py
```

In Edit Mode select **Tools → Wardrobe → Import Period Civilians**. This updates the meshes, recipes, Addressables, UMA index and preset list. To regenerate artwork and both source files from scratch, run the following before exporting. These commands overwrite manual Blender edits.

```powershell
python Tools/Wardrobe/Civilians/textiles.py
blender -b ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend --python-exit-code 1 -P Tools/Wardrobe/Civilians/tailor.py
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 -P Tools/Wardrobe/Civilians/kimono.py -- "$env:USERPROFILE/Downloads/UMA_3.blend"
```

## Checks

Keep the legs under both kimono and the long robes in the Society and Ports sets, including the male fits. Gored Skirt keeps the chosen bottom underlayer. Use the [skirt coverage check](../../UMA/FitAndMotion.md#coverage-and-layering) after import. Inspect `Death01` from the feet and check both sides of `Walk_Formal_Loop` and `Jog_Fwd_Loop`. The front folds follow a single raised knee and the rear folds yield to a lifted heel. A shoe can still break through a narrow hem during a long jogging stride, especially on the male Indigo Haori.

Run `Tools/Wardrobe/Civilians/verify.csx` with Unity CLI script eval in Play Mode in the creator. The script checks all five buttons, 25 wardrobe recipe labels, 13 fits, loaded slots, overlays, motion and icon references. It writes review captures to `AgentPreview/Civilians/`. To refresh the runtime icons run `python Tools/Wardrobe/Civilians/previews.py` after the capture and repeat the import in Edit Mode. On a first import without existing icons, use a local copy of the check with requireIcons set to false for the first capture only.

Area-weighted median shell distances in centimetres to the neutral UMA3 reference bodies in Japanese_Navy_UMA3.blend. The visible fabric sample uses triangle centres in local Blender coordinates, with |x| below 0.114 m and negative y forward. Chest and back span z 1.427–1.560 m, front waist z 1.369–1.427 m. Lapels and ornament geometry are excluded.

| Shell | Chest | Front waist | Upper back |
| --- | ---: | ---: | ---: |
| Male naval block | 1.55 | 1.70 | 1.43 |
| Three male jackets | 1.54 | 1.70 | 1.43 |
| Female naval block | 0.80 | 1.79 | 1.52 |
| Three female jackets | 0.76 | 1.96 | 1.52 |
| Both kimono | 1.45 | 2.43 | 2.24 |

The kimono front hangs over the bust with room for the overlap and obi. Its chest clearance is close to the 1.46 cm jacket_hive.001 benchmark. Check exaggerated DNA, hair clearance under either felt hat, seated poses and full kicks separately.
