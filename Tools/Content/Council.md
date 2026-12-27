# Modding the war council

In the desktop game, choose 3D officers. Copy [Scene.xml](../../Assets/StreamingAssets/Campaign3/Council/Scene.xml) into a [content pack](README.md). For a texture or model replacement alone, ship just the file at its original path and omit the XML.

```text
Mods/
  MyCouncil/
    mod.json
    Campaign3/
      Council/
        Scene.xml
        Models/
          Inkwell.glb
```

Use `{"id":"MyCouncil","enabled":true,"priority":10}` in `mod.json`. Restart the game or re-enter Play Mode after installing a pack. An open council keeps its current scenery. The next council reads the files again.

## Add a model

1. Export a self-contained **glTF 2.0 binary (.glb)** with Y up, metres as units and the origin where the prop should sit. In Blender choose glTF Binary, include UVs, normals and materials, and leave mesh compression off. Embed all textures and buffers. Prefer PNG or JPEG and standard metallic-roughness materials. Keep model sizes reasonable for a small on-screen window.
2. Put the file at `Campaign3/Council/Models/Inkwell.glb` in the pack. Paths in XML start under `Campaign3/Council/`. Use forward slashes and matching case. The loader rejects external file and network requests from a GLB.
3. Inside `<group name="Council table">`, add the following model beside the ledger. The local height of zero is the tablecloth. The map reaches approximately .013 m above it.

   ```xml
   <model name="Inkwell" file="Models/Inkwell.glb"
          position="-1.23 0 -.13" rotation="0 30 0" scale="1 1 1" />
   ```

Unity glTFast loads the default scene (or the first scene when unspecified). The XML transform applies to the whole hierarchy. The council uses static geometry and ignores model lights, cameras and animation. Repeating a file shares its meshes and textures.

Omit `material` to preserve the GLB's own materials and embedded textures. Set `material="brass"` to replace **every material slot on that instance** with the room's brass material. To change just one component, edit its material in the GLB or export the component separately. To replace the built-in notebook, a pack can supply just `Campaign3/Council/Notebook.glb` alongside its manifest.

To change the table itself, replace the entire `Furniture` group with a model. Keep the top surface level with its parent origin to preserve the placement of the objects on it. Adjust seat markers independently if the table height changes.

## Scene reference

- **Coordinates** use space-separated X Y Z values, decimal points and Unity local axes. Positive X goes right, Y goes up and Z goes toward the rear wall. Rotations are Euler angles in degrees. Default position and rotation are zero, default scale is one. glTFast converts the GLB's coordinate system.
- **Objects** live in `<set>`. Nest `group` elements to move related objects together. Other elements are `model`, `cube`, `quad`, `sphere`, `cylinder`, `capsule` and `plane`. All take `name`, `position`, `rotation`, `scale` and an optional `delegates="1 2 4 5"` filter. Omit the filter for all counts. Primitives require a `material` ID. Use `rotation="90 0 0"` for a horizontal quad facing up. The primitive dimensions follow Unity defaults.
- **Materials** have a unique `id`. Optional fields are `texture` (PNG/JPG), `color` (RGB multipliers), `gloss` (smoothness), `metal`, `cutoff` (alpha test), `clamp="true"` to stop repeating, and two-component `tiling` and `offset`. Textures and meshes are loaded when opening the council and released on close. Use small meshes and 1K textures where possible.
- **Lighting** uses directional `light` elements at the root. Set `rotation`, `color`, `intensity` and optional `shadows` strength from 0 to 1. A `cookie` texture projects a pattern controlled by `position` and two-component `cookieSize`. Use `inverseAlpha="true"` for transparent panes. A higher `cookieMip` softens the pattern.
- **Camera** uses an orthographic `camera` with `target`, `rotation`, positive `distance` and `size` (half the visible height). A camera inside a layout replaces the root camera for that count. The view is 1280 × 560.
- **Seating** needs one `layout` for each `count` from 1 through 5, each containing one `chair` and exactly that many `seat` elements. Give each officer a `position` and `rotation` in room coordinates. Seat order follows the agenda. The optional `speaker` group follows each seat's `marker` and `markerRotation` in room coordinates. It can contain the same objects as the set. Officer identities, uniforms and decisions come from the campaign.

## Direct the meeting

Place these optional elements inside `council`. A layout can replace either element for its delegate count.

```xml
<speakerCamera size=".62" pitch="5" headOffset="-.14" opening="1.4" transition=".65" />
<motions chair="Idle" idles="Idle|Idle_Loop|Idle_FoldArms_Loop|Idle|Idle_Loop" speech="Idle_Talking_Loop" />
```

The opening uses the regular camera. After `opening` seconds the camera eases into a medium shot over `transition` seconds. Later turns move directly from the current view. Set either time to zero to skip that step. Omit `speakerCamera` to keep a fixed view.

The medium shot uses the opening camera's distance. Set `size` to half the visible height in metres and `pitch` to the downward angle in degrees. The target height is sampled from the speaker's head once per turn, plus `headOffset` in metres. Each `seat` can set `shotYaw` in room degrees and `shotShift` in metres along the camera's right axis. By default the camera faces the officer straight on. A positive shift places the speaker left of centre. Check the chair's silhouette and tall hats at both ends of the table.

Use exact clip names from **Library 1**, **Library 2** or **Mixamo** in the character creator. Choose standing loops that share the same retargeting poses. The chair uses its own idle. Delegates cycle through the pipe-separated `idles` list from a roster-dependent starting point, each with a different speed and phase. Repeat an entry to make it more common. The speaker turns toward the chair and plays `speech` once after the camera settles. A decision fades the gesture out early. Selecting the next speaker never requires waiting for the animation.

## Overrides and troubleshooting

The highest-priority usable `Scene.xml` supplies the complete room. Any missing assets in a pack inherit lower-priority files at matching paths. Give new models unique paths to avoid colliding with other packs. File paths cannot leave the council content folder.

A failed GLB or image load falls back to the next copy. A scene that cannot be constructed for the current delegate count falls back to a lower-priority scene. Check the log for the rejected path and reason. If no room can load, the meeting continues with portraits.

For older OBJ packs, re-export the models as GLB, update each `file` path and remove the XML `material` attributes where the embedded materials should appear. Older layouts that use `Compass.glb` or `Anchor.png` must supply their own copies or remove the corresponding objects and materials.

The project preloads [CouncilGLB.shadervariants](../../Assets/Campaign3/Runtime/CouncilGLB.shadervariants) for its URP lighting and common glTFast materials. If adding new shader features to the game, capture and include their variants before release. A material that works in the Editor can otherwise lose features in a player build.

[Editor verification](README.md#editor-verification) exercises the bundled layouts, opening and speaker framing, and resource cleanup. To check a custom room in Play Mode, install it in the Mods folder and convene a council. Let the first gesture finish, record a decision, then advance rapidly through two more speakers. Check that the current speaker matches the portrait, the previous gesture fades, and any speaker marker follows the active seat. Adjourn and confirm the room closes.

