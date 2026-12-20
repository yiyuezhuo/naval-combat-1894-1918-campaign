# US Navy summer whites

George Dewey and Alfred Thayer Mahan share the same single-breasted white tunic, eagle cap, white trousers and black service shoes. The fitted meshes, bone weights and packed textures for the three white pieces are in `Summer service uniform.blend`. The tunic has six brass buttons and separate star shoulder boards. Sleeve stripes, pockets and cap details follow the supplied front reference. The back is reconstructed from the male naval fitting block.

The face textures use Dewey's supplied full-length reference and the Mahan photograph registered in the naval leader library. The latter is at `Assets/StreamingAssets/NavalCombat/Pictures/Leaders/Alfred_Thayer_Mahan.jpg`. Each officer has separate DNA, local face adjustments and a removable beard or moustache. Mahan's colours are estimates from the monochrome photograph.

From the project root, run the exporter after editing the packed blend, then choose **Tools → Wardrobe → Import US Navy Summer Service Uniform** in Unity Edit Mode.

```powershell
& $blender -b 'ArtSource/Wardrobe/NavyUS/Summer service uniform.blend' --python-exit-code 1 --python Tools/Wardrobe/NavyUS/export_uniform.py
```

To reconstruct the blend from its references, run these commands before exporting. The painting step uses Pillow, NumPy, OpenCV and SciPy. To update only the two presets after editing their JSON definitions or portrait textures, choose **Tools → Wardrobe → Update Dewey and Mahan Portraits**.

```powershell
python Tools/Wardrobe/NavyUS/paint.py
& $blender -b ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend --python-exit-code 1 --python Tools/Wardrobe/NavyUS/build_uniform.py
```
