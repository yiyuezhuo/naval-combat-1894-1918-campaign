# Italian naval service uniform

The packed Blender file contains Revel’s fitted standing-collar tunic, peaked cap and service trousers. The A-pose supplies the cut and cloth colour. Plain tunic wool covers the left breast. The direct reference for the crowned oval cap badge, angular cap braid and narrow shoulder boards is the photograph in `Assets/StreamingAssets/NavalCombat/Pictures/Leaders/Paolo_Thaon_di_Revel.jpg`. Their metallic colour is estimated from the A-pose.

The star sits forward and below the crown on each side of the standing collar. The portraits in the Italian Navy’s biography show the placement on both service and dress uniforms (printed pages 42 and 94). The crown arches and the five rays are redrawn face-on with simplified facets so they read on the curved collar. The warm metal colour is an estimate. [Rivista Marittima, *Il Grande Ammiraglio Paolo Thaon di Revel*](https://www.marina.difesa.it/media-cultura/editoria/marivista/Documents/supplementi/IlGrandeAmmiraglioPaoloThaondiRevel.pdf#page=44)

To reconstruct from the references, run the first two commands from the project root. To export a manually edited packed blend, run the third command.

```powershell
python Tools/Wardrobe/NavyItaly/paint.py
& $blender -b 'ArtSource/Wardrobe/NavyJapan/Japanese_Navy_UMA3.blend' --python-exit-code 1 -P Tools/Wardrobe/NavyItaly/build_uniform.py
& $blender -b 'ArtSource/Wardrobe/NavyItaly/Italian service uniform.blend' --python-exit-code 1 -P Tools/Wardrobe/NavyItaly/export_uniform.py
```

In Unity Edit Mode, use **Tools → Wardrobe → Import Italian Navy Service Uniform**. The portrait-only menu rebuilds Revel’s preset from the officer and uniform definitions.
