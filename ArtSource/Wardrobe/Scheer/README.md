# Reinhard Scheer

The Human Male 3.0 preset has a custom face texture, face DNA, service coat, peaked cap and removable grey moustache and goatee. The coat has six pairs of buttons, a bow tie, pocket flaps, ribbons and crown cuff insignia. The cap badge follows the curvature of the cap. The beard uses the male face UVs and inherits lip and jaw weights from the head. The trousers, shoes and short military haircut are shared wardrobe pieces.

Edit the three wearable meshes or their packed materials in `Reinhard Scheer.blend`. Run the exporter from the Unity project root, then choose **Tools → Wardrobe → Import Reinhard Scheer** in the Editor.

```powershell
& $blender -b 'ArtSource/Wardrobe/Scheer/Reinhard Scheer.blend' --python-exit-code 1 --python Tools/Wardrobe/Scheer/export_scheer.py
```

To rebuild the source meshes from the supplied front view, run these steps before exporting. The painting script requires Pillow, NumPy, SciPy and OpenCV. The head export runs in the open Unity Editor.

```powershell
python Tools/Wardrobe/Scheer/paint.py '<path to Reinhard Scheer.webp>'
unity command script eval --file Tools/Wardrobe/Scheer/export_head.cs
& $blender -b ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend --python-exit-code 1 --python Tools/Wardrobe/Scheer/build_scheer.py
Copy-Item .artifacts/scheer/ScheerFace.png Assets/ImportedWardrobe/Scheer/ScheerFace.png
```

## Franz von Hipper

Hipper shares Scheer's four clothing recipes and body proportions. His face is based on the project's `Franz_von_Hipper.png` naval portrait. The better exposed cheek supplies detail for both sides. The preset has its own facial DNA and brows, a bare scalp, and a removable moustache and goatee composed from two stock UMA beard meshes. The archival portrait supplies the facial reference only.

Run `python Tools/Wardrobe/Scheer/paint_hipper.py` to regenerate the face texture, then choose **Tools → Wardrobe → Import Franz von Hipper** to update his preset.
