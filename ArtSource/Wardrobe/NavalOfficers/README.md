# Japanese, Russian and Qing naval officer portraits

`uniforms.json` contains the three named appearance records used for the presets. These snapshots preserve the saved clothing, body proportions and palette across machines. Liu Buchan omits the cape from Ding Ruchang's record.

`officers.json` contains the facial DNA, local head adjustments in millimetres, eye and hair colours, and beard settings for each officer. Beard length is in metres. The face study uses the six corresponding photographs from the project's naval leader collection. Colour choices are estimates from monochrome photographs.

To regenerate the skin textures and inner beard layers, run `python Tools/Wardrobe/NavalOfficers/paint_faces.py` from the project root with Pillow, NumPy, OpenCV and SciPy installed. In Unity Edit Mode choose **Tools → Wardrobe → Import Japanese Russian and Qing Officers** to rebuild the recipes, modifiers and presets. Preset portraits and wardrobe thumbnails are rendered from the equipped characters in the creator.
