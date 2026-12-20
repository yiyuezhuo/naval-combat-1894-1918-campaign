# French naval service uniform

The packed Blender source contains Lapeyrère’s double-breasted coat and peaked cap fitted to the Human Male naval block. The preset combines these with the existing dark service trousers and shoes. The lower crown follows the supplied A-pose. The cap embroidery uses the front and side details of Fournier’s 1882 cap, with the three silver stars from the officer reference. [Bertrand Malvaux, item 4212, photographs 3 and 6](https://www.bertrand-malvaux.com/fr/p/19126/casquette-de-contre-amiral-fournier-modele-1882-et-bandes-de-bachi.html)

To regenerate from the A-pose, run the following commands from the project root. The texture script retrieves the two detail views on its first run. The two exporters use the packed French uniform. Guépratte wears the same coat, trousers and shoes as Lapeyrère, with a white cover on his cap.

```powershell
python Tools/Wardrobe/NavyFrance/paint.py
& $blender -b ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend --python-exit-code 1 -P Tools/Wardrobe/NavyFrance/build_uniform.py
& $blender -b 'ArtSource/Wardrobe/NavyFrance/French service uniform.blend' --python-exit-code 1 -P Tools/Wardrobe/NavyFrance/export_uniform.py
python Tools/Wardrobe/NavyFrance/paint_guepratte.py
& $blender -b 'ArtSource/Wardrobe/NavyFrance/French service uniform.blend' --python-exit-code 1 -P Tools/Wardrobe/NavyFrance/export_guepratte.py
```

In Unity Edit Mode choose **Tools → Wardrobe → Import French Navy Service Uniform**. The portrait-only menu updates both presets from the officer and uniform definitions.
