# John Jellicoe

The creator preset uses Human Male 3.0. Its coat, peaked cap and trousers are independent Royal Navy wardrobe items. The preset uses the existing black Russian Navy lace-up shoes and Military Hair. The face uses the male head and a selectable face texture registered to the stock skin UVs.

The front reference supplies the cut of the lapels, chest ribbons, cuff lace, visor embroidery and badge. The badge and eight buttons have geometry. The sides and back are reconstructed around the male naval fitting block. The coat masks the portion of the matching trousers above its hem. The coat tail follows the upper legs and the trouser hems cover the ankle when walking.

| Piece | Triangles |
| --- | ---: |
| Double-breasted service coat | 5,531 |
| Admiral's peaked cap | 2,680 |
| Service trousers | 5,660 |

## Editing

Edit the meshes or packed materials in `John Jellicoe.blend`. Export from the project root, then run **Tools → Wardrobe → Import John Jellicoe** in the Unity Editor.

```powershell
& $blender -b 'ArtSource/Wardrobe/Jellicoe/John Jellicoe.blend' --python-exit-code 1 --python Tools/Wardrobe/Jellicoe/export.py
```

To reconstruct the original meshes and textures from the front illustration, run the following before exporting. The first step uses Pillow, NumPy, SciPy and OpenCV. The male fitting block and its bind matrices are included in the project.

```powershell
python Tools/Wardrobe/Jellicoe/paint.py '<path to John Jellicoe.webp>'
& $blender -b ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend --python-exit-code 1 --python Tools/Wardrobe/Jellicoe/build.py
Copy-Item .artifacts/jellicoe/JellicoeFace.png Assets/ImportedWardrobe/Jellicoe/JellicoeFace.png
```

Neutral chest and sleeve clearances measured 1.63 cm and 1.29 cm respectively, using area-weighted median triangle-centre distance to the fitted male body. The comparable male naval jacket has approximately 1.54 cm at the chest and 1.29 cm at the sleeve. In the creator the preset, all three wearable slots, cap removal, and two phases of Library 1's Walk_Formal_Loop were checked.
## Comparing the two officers

**John Jellicoe** and **David Beatty** use the same Human Male 3.0 body settings, palette, hair, jacket, cap, trousers and shoes. Each face recipe carries its own albedo and local mesh modifier on the male head. The preset supplies the matching face DNA and brows. The localized offsets adjust the nasal bridge, tip, lip corners and chin, in addition to the proportions available through DNA.

Beatty's texture uses the project's oblique black-and-white portrait in `Assets/StreamingAssets/NavalCombat/Pictures/Leaders/David_Beatty.jpg`. The near cheek provides tonal detail for the part obscured by the visor. His skin colour comes from the same stock face palette as Jellicoe's.

Regenerate Beatty's texture, then use **Tools → Wardrobe → Update Jellicoe and Beatty Portraits** in Edit Mode to update the two face recipes and presets independently of clothing export.

```powershell
python Tools/Wardrobe/Jellicoe/paint_beatty.py
Copy-Item .artifacts/jellicoe/BeattyFace.png Assets/ImportedWardrobe/Jellicoe/BeattyFace.png
```
