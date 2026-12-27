# Anime Female hairstyles

Edit `LicyHair` in `Hairstyles.blend`. The scene includes the race head, UMA skeleton, bindings and packed textures. Licy has chestnut hair with red bows and swept ends. The side and rear volumes were interpreted from the front illustration `Licy.png` in the supplied GPT_Material folder.

The roots follow the head. The longer strands gradually shift their weight to the upper torso. The LOD 0 export contains 21,528 triangles and a face-width shape.

## Export and import

From the project root, use Blender to export the saved edits, then run **UMA → Import Anime Female Hairstyles** in Unity Edit Mode.

```text
blender -b ArtSource/AnimeFemale/Hairstyles.blend --python-exit-code 1 --python Tools/AnimeFemale/export.py -- LicyHair
```

To reconstruct Licy Hair and its atlas from the race head, use the following command. It rewrites `Hairstyles.blend` and `Assets/AnimeFemale/LicyHairColor.png`. Use a separate checkout to preserve hand edits.

```text
blender -b ArtSource/AnimeFemale/AnimeFemale.blend --python-exit-code 1 --python Tools/AnimeFemale/build_hairstyles.py
```

## Removal check

The coiled-bun style, the illustrated traveler's silver hair and the bridal hair and stockings were retired. The traveler's hat and boots were already absent from the Unity inventory. The [traveler generator](../../Tools/AnimeFemale/build_roc_elaina.py) and [importer](../../Assets/AnimeFemale/Editor/ROCElainaImporter.cs) retain only the coat and satchel for that outfit.

1. Export Licy Hair from the edited file. Repeat after reconstructing it from the race head. The mesh JSON and color atlas matched the original bytes in both checks.
2. In Edit Mode, compare retained entries in the UMA index, Addressables, the randomizer and the sample Creator's hair and leg lists. All matched the previous values and order. All wardrobe entries in 147 presets resolved. **Tools → Wardrobe Release → Rebuild Original Pairings** left `Originals.json` unchanged.
3. In **Index Based Character Creator**, show incompatible items under **Wardrobe**. Check **Hair**, **Chest** and **Socks** on Anime Female and Human Female 3.0. The retired items were absent from the menus and indexed random pools. Equipping Licy on Anime Female produced the expected slot and material with no Console errors.
