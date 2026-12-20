# Anton Haus

The Human Male 3.0 preset wears a double-breasted reefer, an independently removable boat cloak and a soft peaked cap. It uses the existing dark Royal Navy trousers and Russian Navy shoes. The supplied full-length print sets the silhouette, facial proportions and beard. The supplied colour photograph provides the cap embroidery, strap and peak. Wool, skin and hair colours are estimates from the monochrome portrait.

From the project root, bake the textures and face, build the editable clothing in Blender and export the three pieces.

```powershell
python Tools/Wardrobe/NavyAustria/paint.py
& $blender -b 'ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend' --python-exit-code 1 -P Tools/Wardrobe/NavyAustria/build_uniform.py
& $blender -b 'ArtSource/Wardrobe/NavyAustria/Haus service uniform.blend' --python-exit-code 1 -P Tools/Wardrobe/NavyAustria/export_uniform.py
```

In Unity Edit Mode run **Tools → Wardrobe → Import Austro-Hungarian Navy Service Dress**. For face DNA or preset thumbnail changes, run **Tools → Wardrobe → Update Anton Haus Portrait**.
