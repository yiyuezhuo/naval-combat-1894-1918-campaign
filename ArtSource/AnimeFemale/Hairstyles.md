# Anime Female hairstyles

Edit the meshes in `Hairstyles.blend`. The scene includes the race head, UMA skeleton, bindings and packed textures. Licy has chestnut hair with red bows and swept ends. Holygirl has ash-blonde hair with coiled side buns, a centre fringe and loose waves. The side and rear volumes were interpreted from the front illustrations. The reference files are `Licy.png` and `Holygirl.png` in the supplied GPT_Material folder.

Bride 4 retains the bridal strands and texture from `ArtSource/Wardrobe/Bride4/Bride4_UMA3.blend`. Its crown fits the anime skull. A lining beneath the original hair cards samples the same color atlas. All three hairstyles follow the head at the roots and progressively follow the upper torso through the lengths. Each contains a face-width shape.

The Unity LOD 0 meshes contain 21,528 triangles for Licy Hair and 27,216 for Holygirl Hair, including their accessories.

## Export and import

From the project root, use Blender to export the saved edits, then run **UMA → Import Anime Female Hairstyles** in Unity Edit Mode.

```text
blender -b ArtSource/AnimeFemale/Hairstyles.blend --python-exit-code 1 --python Tools/AnimeFemale/export.py -- Bride4AnimeHair LicyHair HolygirlHair
```

To reconstruct the hairstyles and two strand atlases from the neutral race head and original Bride 4 source, run the following in a separate checkout if preserving hand edits. This rewrites the editable hairstyles file.

```text
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 --python Tools/AnimeFemale/build_hairstyles.py
```
