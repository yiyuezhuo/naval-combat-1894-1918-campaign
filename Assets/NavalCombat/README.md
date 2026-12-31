# Naval combat — Unity import

## Ship Class editor

See the [ship appearance guide](ShipAppearance.md) for sources, modeling examples and the scenario audit. The [review list](ShipAppearanceReview.md) tracks unresolved historical and battery discrepancies.

In Unity, choose **Naval Combat > Open Ship Class Editor** to open `Assets/NavalCombat/Scenes/ShipClassEditor.unity`. In the standalone game, choose **Ship Class Editor** from the main menu. The Windows build command includes both naval scenes. The editor uses UI Toolkit at runtime and runs in the player without UnityEditor APIs.

Open the **Weight** tab to compare estimated required tonnage with displacement, check the margin or overload, review the breakdown and adjust machinery and fuel load. Overweight designs can still be saved. See [the weight model, historical comparisons and catalog results](ShipWeightModel.md).

The left column shows a bow-right plan and an orbit/pan/zoom preview. The right column contains General, armor, Battery, rapid-fire, torpedo and notes tabs. Select a Battery to place mounts through the 3×3 regions or Exact handles. Torpedo mounts use the same placement workflow. Exact movement updates the logical region, highlights the grid, and preserves custom firing arcs; default arcs follow the new region. Horizontal positions are beam/length fractions. Explicit symmetric pairs always synchronize parameters, mirrored arcs, positions and deletion. The symmetric toggle controls creation; a centreline placement creates one mount. The editor has no undo/redo.

Automatic fields are recorded in optional `ShipClass.authoring` XML metadata. New classes use inferred defaults; existing classes without this metadata retain their original values. Each dimension, machinery table, armor location and supported battery table can independently switch between automatic and custom. Appearance overrides can retain automatic placement through `automaticPosition`; legacy overrides remain exact by default. Save As remaps class/battery/mount IDs and all editor references.

**Save** writes `StreamingAssets/NavalCombat/ShipClasses.xml` through temporary-file replacement and keeps a `.bak`. Unchanged catalog entries are preserved as XML, and concurrent external modifications are detected. This storage mode requires a writable local StreamingAssets directory and is intended for standalone desktop players; the editor entry is omitted from WebGL. No user-data library abstraction or WebGL persistence has been added.

Default penetration uses the fitted model extracted from `Late-Qing-Naval-Combat-Demo/Assets/Scripts/NavalCombat/ShipClassEditor.cs` (standard range marks through 36,000 yd, fitted vertical/horizontal penetration, range bands, and rounds per two minutes). Fire control tables and optional McCoy/Okun calculation helpers were ported from `meiji-oligarchy-data-hoarding/game/src/NavalCombat.Application/Editing`. These are source copies; neither source checkout is modified or required at runtime.

Run `dotnet test Tools/NavalCombat/Tests/NavalCombat.Tests.csproj` after Unity compilation. In the editor scene's Play mode, `await NavalCombat.Unity.Editor.ShipyardValidation.Run()` checks native fields, chart transactions, actual pointer placement and handle dragging, symmetry, runtime save/reopen, Save As and the class picker. Its save checks use a temporary catalog and leave the project catalog untouched. Results are written to `.artifacts/shipyard-validation.txt`.

Open `Assets/NavalCombat/Scenes/NavalCombat.unity` (or **Naval Combat > Open Battle Scene**) and enter Play mode. Select a scenario, then a fleet or command post. Fleet command, role playing and observation use the original BattleSession permissions. No UMA setup is required.

The UI uses UI Toolkit with `Runtime/Resources/Naval/NavalScreen.uxml`, `NavalScreen.uss`, and a custom theme. The sea, procedural ships, coastlines and effects use Unity rendering. Left-click selects a ship. Right-click a ship to open its tactical menu or the sea to order a course. In 3D and chart views, use WASD to pan relative to the screen and Q/E to rotate left/right. In 3D, hold T to tilt up toward the horizon or G to tilt down toward the sea. Panning stops camera follow. Drag with the middle button to pan, or hold Shift while dragging to rotate. Use the wheel or press R to zoom in and F to zoom out. Hold either key for continuous zoom. Space pauses. In bridge view, left-click a ship to select a target. Middle-drag to look around on the bridge or deck. On deck, you can also right-drag to look around and left-drag horizontally to turn your character. The unit list remains usable when overlapping map labels are suppressed. The inspector scrolls to weapon controls and the combat log.

Select a ship and Ctrl + right-click the sea to open the point menu. Choose **Append waypoint** to start a route or extend the white line. The first waypoint takes direct control of the ship at its ordered speed. A new course clears the route. **BOL torpedo launch** uses the bearing to the clicked point. Right-click an enemy ship for **Torpedo Attack** at the predicted intercept point or **Attack Details** for gunnery hit chances.

Enable **Right drag as middle drag on maps** in Settings to use either button for camera controls in tactical battles and on the campaign map. This moves right-click orders from press to release. On deck and in the ship and character editors, both buttons always provide the same drag controls.

## Imported scope

- 38 standalone XML scenarios, ship/weapon/leader catalogs, original simulation, gunnery, torpedo, damage, AI, formation and victory rules.
- Fleet/role/observer entry, pause and 1/5/20/60/120× simulation speed, 2D chart, 3D and bridge views, ship records, weapon targeting, ammunition selection, fire control detail, combat log and results.
- Original procedural ship geometry, gun, torpedo and catastrophic explosion effects, two optional music tracks, and simplified Chinese, traditional Chinese, Japanese and English resources. The UI uses the bundled Noto Sans font for the active language first. For missing glyphs, it checks the English, Japanese, simplified Chinese and traditional Chinese fonts in that order, skipping the active font.
- Natural Earth 1:50m and 1:10m coastlines are visual only. Ships retain original ship collision rules; navigation does not avoid land.

This is a one-time source import. There is no dependency on the source checkout at runtime, no political campaign/UMA integration, no content editor, and no in-battle save migration. Unity presents the existing combat rules through UI Toolkit, retaining the original tactical menus, parameter dialogs, dossier tabs and links, torpedo analysis and history/weapon diagrams. Windows are in-game overlays with nested back/close behavior rather than Avalonia OS windows; fonts and custom-rendered charts are not pixel-identical. Naval data and code are isolated under this folder and `StreamingAssets/NavalCombat`.

## Compiler and compatibility

Verified with Unity **6000.6.5f1** on Windows. Its bundled Roslyn compiler accepts C# 12 through assembly-local `csc.rsp` files containing `-langversion:12`. This preserves collection expressions, primary constructors and other original syntax without changing the project's default language settings. This is a locally verified compiler configuration, not a claim that all C# 12/.NET 10 APIs are officially supported by Unity.

The source targets .NET 10; Unity uses .NET Standard 2.1. Consequently, a small compatibility file supplies `IsExternalInit` and internal `MaxBy`; four imported source files replace unavailable static argument-guard APIs with equivalent explicit checks. Rendering helper copies replace `MathF.Tau` and the single-argument `Array.Clear`. Unity MonoBehaviour scripts use block namespaces for script import compatibility. The core does not depend on Unity and still advances in original one-second simulation steps; Unity physics does not resolve naval hits.

## Build and checks

- **Naval Combat > Build Windows** creates `Builds/NavalCombat/NavalCombat.exe`. Distribute the entire output folder. This build command explicitly includes only the naval scene and does not replace the project's configured build scene list. Other existing Resources assets may still be included by Unity.
- After Unity compiles, run `dotnet test Tools/NavalCombat/Tests/NavalCombat.Tests.csproj`. These imported tests reference the actual Unity-built core/application assemblies. Three source test files requiring the excluded content-editing API were not imported.
- `NavalCombat.Unity.Editor.NavalValidation.Smoke()` checks tutorial, Ulsan and the 244-ship Jutland scenario, advancing each simulation and verifying pause/finite coordinates.
- In the naval scene in Play Mode, run `await NavalCombat.Unity.Editor.NavalUiValidation.RunFormationTutorial()` to play the 16-step Medium Naval Battle Tutorial through the first destroyer salvo. The check loads its own exercise and leaves it paused at the completion panel.
- Launch the Windows executable with `--naval-smoke <absolute-output-directory>` in a visible window to load those scenarios in the actual player, check observer controls, advance simulation, render all three camera modes, write screenshots and `player-smoke.txt`, then exit. Hidden windows cannot capture a backbuffer and their update-loop rate is not a rendering benchmark. Frame rates from visible runs are local observations, not performance guarantees.

## Guided naval tutorials

The main menu's **Tutorials** dialog opens Basic Naval Battle, Medium Naval Battle or the campaign tutorial. Both naval exercises share the prompt panel, map markers and navigation in `Runtime/NavalTutorial.cs`.

`TT - Naval Formations.scen.xml` starts with Tutorial 4's time, positions and first four battleships. The 2nd Destroyer Division and Sevastopol come from the Yellow Sea scenario and start undeployed. Keep the ships within each division in sailing order. `Runtime/NavalFormationTutorial.cs` places the reinforcements relative to the player's ships when each exercise begins. Space resumes at 60× by default. The camera faces north and stays still during maneuvers. It frames the exercise at the start and when each reinforcement appears. After the control chain reverses, Shikishima turns left to 070° and leads the new column. The destroyers take station relative to Shikishima, respond to her turn to 120° and screen her. The battleships hold fire for the torpedo run. The lesson ends eight simulation seconds after the first destroyer launch, or after ten simulation minutes if the run stalls.

## Provenance

Source: `meiji-oligarchy-data-hoarding`, commit `e420f1478a1ca5accecf337fff838589dea61648`. Original CoreUtils, NavalCombatCore, YYZLib, application runtime/scenario code, selected geometry helpers, localized strings and data were copied into this module. The source repository is not changed or synchronized by this import. GeographicLib.dll and SunCalcSharp.dll are copied unchanged from the source's `game/src/NavalCombat.Core/lib` directory, which contains no accompanying license files.

Audio attribution and original source URLs are shipped in `StreamingAssets/NavalCombat/Credits/`. The two music recordings are streamed from MP3 files listed in `StreamingAssets/Music/playlist.json`. See [content packs](../../Tools/Content/README.md) for overrides. Natural Earth source metadata/readmes accompany the coastline files. Preserve these credits when distributing the player.

The source checkout already contained uncommitted naval changes (including torpedo evaluation and localization). This import uses that working-tree snapshot, not solely the commit tree. `import-manifest.json` records imported code hashes and corresponding source paths so the copied version is identifiable without setting up continued synchronization.

## Validation — 2026-11-12

- 109 imported xUnit tests passed against Unity-compiled assemblies.
- Windows x64 build succeeded with zero build errors (1,089,569,513 reported bytes, including existing project Resources).
- Visible Windows player integration check: PASS for 1, 10 and 244 ships, simulation advancement, observer read-only controls, screenshots and camera transitions. The short frame-rate sample measures a paused scene, not sustained combat performance.
- Manual Windows-player checks: scenario search/loading, selecting a ship captain's post, disabled commands on another friendly ship, right-click course orders, 20× advancement, pause, 3D/bridge views and battle conclusion with victory points. Editor checks also covered Chinese text and fleet command.
- Existing project shader/compiler warnings remain; there were no naval compile errors or errors in the successful visible-player check. The first hidden-window check could not capture screenshots and is not counted as a rendering pass.

## UI restoration — Editor validation, 2026-11-12

The current UI revision is validated in Editor only, as requested. The Windows results above describe the earlier import, not this revision.

- Restored ship-context commands: detach, reverse chain, follow/relative station, formation parameters, enemy attack/cancel, dossiers and torpedo analysis. Blank-sea course orders remain separate and respect command permissions.
- Dedicated follow/relative/formation dialogs validate input before applying. Dossiers contain tabs, linked records, two-column facts, armor tables, ship plans, virtualized ship logs and original history aggregates. Nested dialogs restore the parent and the previous simulation speed.
- Torpedo analysis uses the original evaluation snapshot, target/mount selection and intercept geometry, with pan, zoom and fit. Weapon sectors and penetration/history charts use UITK Painter2D. Historical text now uses the earlier Unity project's Markdig-based renderer, including tables, lists, code blocks, selectable text, inline links and images. Its styling is adapted to this interface; the earlier project's overall GUI is not imported.
- Restored dynamic control and OOB views, global battle log, ship damage/propulsion/weapon readouts, plan image, bridge controls and display settings. Restart/return actions have discard confirmation; final results and fault details have their own actions.
- Expected invalid orders are displayed as UI validation messages. Language changes no longer issue orders or reload coastlines from translated labels.
- `await NavalCombat.Unity.Editor.NavalUiValidation.Run()` in Play mode verifies menus, applied orders, invalid parameters, dossier nesting, torpedo diagrams and observer permissions. Results are written to `.artifacts/naval-ui-validation.txt`.
- Core simulation rules were not changed by this UI revision. No UMA linkage, content editors or ongoing source synchronization were added.
- Final Editor run: all 21 UI checks passed. Ulsan advanced 2 simulation seconds over 124 rendered frames; after initial loading, Jutland (244 ships) advanced 3 seconds over 183 frames. These short samples demonstrate live progression, not sustained-combat benchmarks. Jutland emits 61 original data-registration warnings for generated missing object IDs; no runtime errors were observed.

## Native UITK controls and compact layout

- Battle OOB, dynamic command and post selection use native `TreeView` with stable object-to-item IDs. Fleet modes and dossier pages use native `TabView`.
- Global battle logs, dossier ship logs and armor records use `MultiColumnListView` with virtualized rows.
- Pause, confirmation and formation dialogs size to their content within screen bounds. Dossiers and graphical analysis retain larger scrollable layouts; the dialog stack preserves parent content and prior simulation speed.
- Time controls share the header with the scenario title and clock. Camera controls sit above/inside the map. Right-click tactical commands are no longer repeated in the inspector; maneuver, damage and weapon readings use compact aligned rows. Display/audio controls remain in Settings.
- Map-label projection runs every `LateUpdate`, after the camera (explicit script execution order). It no longer waits for the 0.25-second status refresh. The current validation samples eight pans between status ticks and checks label projection error.
- MarkdownRenderer and Markdig.dll were copied from `Late-Qing-Naval-Combat-Demo`; Unity link/image service dependencies were adapted locally. Licenses are included under `Plugins`.
- `await NavalCombat.Unity.Editor.NavalUiValidation.RunNative()` verifies native selection/page behavior, column geometry, dialog sizing, Markdown table/link rendering and label tracking. Only Editor validation is required for this revision; no Windows build is run.

Final native-control validation: 21 existing interaction checks plus 10 native-control/layout checks passed in Editor; all eight map-pan samples had zero measured label projection error. Console had no errors or warnings in this run.
## Chart ship detail levels

Default ship display scale is 1. In 2D, ships with a projected scaled length of roughly 28 pixels or more retain the mesh; smaller ships use a fixed 22-by-8-pixel heading symbol, and ships below roughly 2 pixels use a fixed 6-pixel point. Threshold hysteresis (24/32 pixels for mesh/symbol and 1.7/2.4 for symbol/point) prevents flicker near boundaries. Pixel sizes refer to the camera render viewport, not a percentage of the window. Marker rendering and picking share the selected detail level. 3D uses the requested display scale and bridge view stays at real scale.

Editor verification checked model/symbol/point transitions at five zoom levels, constant symbol dimensions at different zooms, picking in all three levels, and return to mesh rendering in 3D/bridge. No Windows build was run.

## Ocean, wakes and runtime hierarchy

Shell-trail correction: both head and tail now sample the same visual arc; the former tail incorrectly interpolated at sea level, producing a long downward rod. Trails taper/fade and are capped at approximately 120 render pixels and 175 metres (increased fivefold at user request); a separate two-pixel bright head is also shown in projectiles-only mode. The line shader now reads vertex colors and blends alpha. Editor checks covered three flight phases at three camera depths (all tail arc errors zero), head-only mode, and a paused synthetic volley screenshot. Synthetic events were cleared afterwards. This remains a compressed visual replay of resolved shots, not a physical trajectory simulation. Results: `.artifacts/naval-shell-validation.txt`.

The ocean uses procedural multiscale ripple normals, sea-state-dependent roughness, sky-tinted Fresnel reflection, sun highlights and distance haze. This is a visual shader, not a fluid simulation or scene-reflection system. Wakes sample ship positions, broaden and fade over 90 simulation seconds, and scale their strength with speed. Scenario entry seeds a straight steady-motion wake; subsequent samples follow actual motion. Batteries have no wakes and point-level chart markers hide them. Water animation and wake aging pause with the battle.

Runtime objects live under `World (runtime)`: `Environment`, `Ships`, and `Effects`. Each vessel has a stable identity container containing its Model, chart marker and wake. Model carries vessel position, heading and display scale; its Weapons children carry local mount rotation, and barrel children carry local recoil translation. The identity container remains at the world origin so historical wake positions do not inherit vessel movement. Geometry and materials remain shared. Ship meshes and markers are no longer global render slots; only transient line effects retain that pool.

Editor verification: 157 frames advanced during the pause/run check; the paused surface clock stayed unchanged, then advanced 1.80 seconds while running; point-level chart view had no visible wakes. Near 3D screenshots were visually reviewed and the current console had no errors or warnings. No Windows build was run. Results: `.artifacts/naval-ocean-validation.txt`.


## Unity ship transforms

Ship views cache their MeshFilters and Transforms, create geometry nodes lazily on first display and retain them across chart detail changes. Layout revisions rebuild only the affected Model subtree. Scenario replacement releases owned views and shared scene meshes. The geometry generator and battle-state angle and recoil adapter remain independent of Unity scene ownership.

The original hierarchy checks compared 120 mount poses across three headings and two scales. Positions matched the previous formulas within 0.001 metres and angles matched exactly. See `.artifacts/naval-hierarchy-validation.txt` for the original tests of recoil, stationary wakes, model reuse and scenario cleanup.

### Ship sinking

`SinkingMotion` uses the interpolated simulation clock and a stable ship ID. Structural loss takes 10–20 simulated minutes, flooding 5–15 minutes, settling 15–30 minutes, capsize 2–5 minutes and explosion 30–120 seconds. At ×60 each simulated minute takes one second of playback. The effect uses no combat random draws.

The ship lists and settles for the first 60%, takes water over the deck until 85% and plunges in the last 15%. If a `SinkingState` is already active, its elapsed time counts toward the sequence. A flooding obstruction waits at 85% until the rules remove it, so a delayed roll can extend the total duration. The loss record preserves the cause, time and prior progress across saves. The presentation never postpones combat removal.

The hull, weapons, masts and fittings sink together. Once submerged, the model disappears in 3D and the chart retains a dim symbol or dot subject to contact visibility. Older saves with no loss record show destroyed ships in this final state. Destroyed land batteries keep their original static ruins.

## Battle HUD redesign

This revision follows the new Unity HUD requirements rather than the Avalonia panel layout. Settings, pause/speed and clock share the top bar with fleet toggles, camera controls, report and map framing controls. Scenario title, the participation/status strip and duplicate restart are absent from battle view; language is configured in Settings. The two fleet toggles are mutually exclusive and initially off.

The right HUD and compact six-entry text log overlay the camera with translucent backgrounds. Vessel information, damage and armament fold independently while retaining the ship name, damage percentage bar and undamaged weapon counts. Doctrine and weapon command widgets are no longer displayed there. Log details use a large dialog with a virtualized plain list of all battle logs, not the 80-entry HUD query limit.

Victory report uses the existing VictoryStatus model also used by the earlier Unity project: faction scores/victory levels and ship-type losses in Summary, plus per-vessel initial/current damage, yellow/red/empty damage segments and firing/damage statistics in Detail. The main battle camera still renders directly to its viewport.

The square vessel preview offers 2D, 3D and Hidden. The plan uses heading minus 90 degrees and diagonal fitting, matching Avalonia ShipDetailControl's orientation convention. The live 3D view uses a separate 512-square RenderTexture camera looking at the actual battlefield. There are no duplicate preview vessels, water planes or wakes. Models near this camera remain active even when the main chart substitutes symbols/dots: layer 30 hides those models only from the main camera; layer 29 hides chart symbols/selection/routes from the close-up. Nearby ships, sea, wakes and world effects are shared. Hidden/2D modes disable the close-up camera; destruction releases its render target.

Editor validation: 23 layout/interaction checks passed (fleet exclusivity, camera resizing, collapsed persistent headers, report contents, log dialog, preview geometry/modes and settings placement). Settings language Apply was exercised and restored; a live battle run moved vessels, updated the preview and exposed all 20 generated log entries in details. That simulation emitted one existing core auto-ID warning for a DamageControlModifier. The final fresh Editor run had no errors or warnings. Screenshots and checks are under `.artifacts/hud-*.png` and `.artifacts/naval-hud-validation.txt`. No Windows build was run.

## Full-screen main camera

The main naval camera now keeps its default full-screen viewport. UI geometry no longer writes Camera.rect: the viewport geometry callback and UpdateViewport calculation were removed. Fleet panes, the bridge toolbar, logs and other HUD elements are overlays/input regions only. The main and bridge toolbar backgrounds are translucent. Screen transitions preserve the preview layer exclusion so detailed world models retained for the close-up do not overlap their chart symbols in the main camera.

Editor checks covered Chart, 3D and Bridge with the fleet sidebar both open and closed: viewport and pixel rectangle stayed full-screen, and panel toggles did not alter the camera pose. Both toolbar backgrounds were translucent and the preview layer remained isolated. No console errors or warnings were observed; no Windows build was run. Results: `.artifacts/fullscreen-camera-validation.txt`.

### Shared battlefield gunnery effects

Resolved shots now produce a short muzzle flash and lingering smoke, followed by water spray/mist for misses when the displayed shell reaches its endpoint. Battery muzzle origins use the firing mount/barrel geometry; weapons without a matching model muzzle fall back to the reported shooter position at deck height. The rules expose hit/miss and target coordinates, not a physical miss location, so miss dispersion is presentation-only and shared by the shell endpoint and splash. Hits do not spawn a water column at the hull. These are shared world-space Unity particle systems, visible to both cameras, with gravity-driven spray, pause/resume, bounded particle counts and per-frame burst budgets; no per-shot GameObjects are instantiated. Existing visual flight timing remains compressed at simulation speed. Scenario reload clears effects.

Editor verification passed ten checks covering muzzle resolution, arrival timing at 120x, pause/resume, single emission, camera visibility, hit/miss distinction, expiry and reload cleanup. Visual captures: `.artifacts/muzzle-flash.png`, `.artifacts/shell-splash.png`; checks: `.artifacts/gunnery-effects-validation.txt`. No Windows build was run.

Gun smoke, spray and mist use the presentation clock multiplied by the square root of battle speed, capped at 4×. Flashes retain their original duration. Pausing freezes all four systems. The dense column follows a time-compressed arc, while mist keeps the longer, calibre-dependent lifetime. Wind drift follows the same Beaufort and swell approximation as funnel smoke.

### Searchlights

The battlefield reads port and starboard status from the model. Each enabled side trains one available fitting or uses a bridge-wing light if no fitting exists. Automatic tracking corrects for the distance between the lamp and ship centre when a visible gunnery target matches the assigned bearing. The chart outlines the full 30° sector out to 3,500 yards for a selected, inspectable ship.

Perspective cameras show a narrow core, soft atmospheric scattering and directional glare. The depth buffer clips the visible volume at opaque surfaces. The closest 12 beams to each camera contribute light to ships, water, spray and smoke. The beams themselves remain visible beyond that budget. Surface shading approximates light falloff without casting searchlight shadows. Visibility rules filter sources before rendering.

### Scenario sun and day/night rendering

NavalSunlight reuses ScenarioState.GetSunPosition (the same SunCalcSharp ephemeris used by combat day/night rules). It consumes scenario UTC time directly; the UI timezone is display-only. At each main/preview camera render, the camera's horizontal world position is converted back to latitude/longitude and solar azimuth/elevation are converted to Unity east/up/north. Camera-local Skybox components and ship/ocean materials share these parameters, without modifying global RenderSettings or other scene cameras. The procedural sky includes a solar disk, horizon gradient and twilight glow; ocean reflection samples the same sky function. Direct sunlight fades out at sunset; ambient light transitions through twilight to a dim night baseline. Wake/smoke/splash brightness follows the environment, while muzzle flashes remain emissive. Atmospheric colors are an approximation, not a weather or physically based scattering simulation.

Editor validation: 11 checks passed for both camera paths, shared material direction, noon/night illumination, paused time, and UTC interpretation. The Ulsan 05:20 local opening is civil twilight (sun about -5.4 degrees altitude). Captured noon, night and sun-facing views under `.artifacts/solar-*.png`; checks in `.artifacts/solar-lighting-validation.txt`. No Windows build was run.

## Manual scenario catalog and platform loading

`../StreamingAssets/NavalCombat/ScenarioCatalog.json` is the manually maintained catalog. Each entry supplies `file`, `historical`, `startUtc` and `recommendation` (`recommended`, `neutral`, or `discouraged`). Keep the timestamp synchronized with the scenario when editing it. Listed scenarios are ordered historical-first, then by UTC date; filename breaks ties. Neither the Editor nor a build regenerates this file.

Recommendation provenance: the original Unity project's `Assets/DynamicStringTableCollection/Dynamic Table Shared Data.asset` maps filenames to IDs; `Dynamic Table_en.asset` supplies the star/triangle suffixes. The four retained recommended scenarios are Pundo, Yalu River, Ulsan, and Yalu River (Beiyang with foreign ships). All seven tutorials and both Jutland scenarios are discouraged in addition to the four original discouraged scenarios. Current totals: 38 listed, 4 recommended, 21 neutral, 13 discouraged. The archive exposes three recommendation filters and defaults to excluding discouraged scenarios.

Editor/Standalone selection loads the manual catalog and additionally scans the top-level naval data directory when opening/returning to the archive. Unlisted files are prepended and visibly marked; ordinary filters still apply. Android/Web use only the catalog. `NavalCatalogBuildCheck` runs before builds and warns for unlisted scenario files (and missing listed files), without rewriting the catalog.

`UnityScenarioSource` reads scenario previews, scenario XML and referenced Leaders/ShipClasses/NamedShips XML through UnityWebRequest. It preserves Android jar and Web URL roots, escapes relative path segments, rejects escaping references, supports cancellation/Abort and request disposal, and caches successful shared XML until the next catalog refresh. Preview selection cancels the previous preview and rejects obsolete results. Requests yield frames on the Unity main thread; no Task.Run was added. FileScenarioDataSource remains available for non-Unity file-based consumers. Coastline binary loading/threading, AOT/serialization/DLL handling and responsive screen layout are outside this change.

## Touch map controls

Map input uses UITK pointer coordinates rather than Mouse.current. Tap selects; one-finger drag pans the chart/3D view or looks around in bridge view; pinch zooms; two-finger drag orbits in 3D. Holding for 0.5 seconds invokes the existing right-click action: a ship opens its tactical menu, open sea issues an independent heading toward that point for the selected commandable ship. Moving over 12 screen pixels cancels the hold; adding a second finger, UI interaction, cancellation, focus loss or a modal prevents pending commands. Once multi-touch ends, remaining fingers cannot issue a single-finger command until lifted. Touch menus have larger hit areas and the map hint changes to touch controls. Existing mouse gestures remain available.

Editor verification: 54 catalog/loading checks (including all 38 previews, complete XML bundle/battle loading, filters, cancellation, Android/Web URL construction, and a temporary unlisted scenario/build warning) plus 16 injected-pointer checks (selection without an enabled mouse, drag/pinch/orbit, long-press menu/course, single firing and UI/modal cancellation). Temporary scenario files were removed. Results: `.artifacts/manual-catalog-validation.txt`, `.artifacts/touch-input-validation.txt`; screenshot `.artifacts/manual-catalog.png`. No Windows/Android/Web build or physical touch-device test was run.

## Naval combat soundscape

`NavalSoundscape` uses Unity's DSP clock to schedule a stereo bed of cannon fire. Shot batches raise its intensity, which decays and expires after three seconds without a report. It spaces onsets at least 0.2 seconds apart and excludes the most recent take from each side when choosing the next one. The near and distant cuts share a take number. Its random stream is independent of the simulation. Cannon sounds run at real-time speed even at high simulation rates.

`NavalWorld.PresentDamage` signals `NavalAudio` when it presents a magazine or cargo explosion. The same once-per-ship check covers shell impacts, torpedo damage and delayed catastrophes. The main camera determines pan and off-screen attenuation. Ordinary impacts, fires and the ship preview do not trigger the large explosion. Torpedo launches retain their 0.6-second cooldown per ship.

`Resources/Naval/Audio/CombatAudio.asset` references ten preloaded PCM effects and the `NavalCombat.mixer/CombatEffects` group. The pool holds ten 2D AudioSources using PlayScheduled. A blast can reclaim the ordinary voice closest to its end when the pool is full. Off-screen gain is 0.39810717. Pausing, modal dialogs, leaving battle, reattaching a session, disabling effects, zero volume or an audio-device change clear active and scheduled voices. Music uses a separate source. Shared gain limits the estimated input peak to 0.85 before compression.

Takes 0–2 retain the original Avalonia timing and filtering with +6 dB gain. Take 3 uses a separate six-inch cannon recording. The [sound credits](../StreamingAssets/NavalCombat/Credits/sound-effects.json) include the CC0 sources, preview file hashes and processing settings. The new clips use 48 kHz floating-point mono decoding, second-order Butterworth filters, raised-cosine fades and peak normalization before export as stereo PCM16.

Editor check in Ulsan with controlled damage events verified magazine and cargo playback, repeated damage suppression, ordinary damage, pan, off-screen gain, pause, modal and mute gates, pool saturation and repeated attachment. A deterministic check over 64 seeds produced 2,734 onsets with no repeated take from either side. The stereo test capture peaked at 0.284 at the default 0.30 effects volume.

### Original migration checks

The dedicated CombatEffects compressor is configured at -9 dB threshold, 10 ms attack, 100 ms release and 0 dB makeup. Editor verification: 157 deterministic scheduler assertions, 29 playback/lifecycle checks, and a ten-voice full-volume stress capture passed. The stress capture's listener peak was 0.761, below full scale; actual nonzero source and listener samples were verified. This is signal/behavior validation, not a subjective listening assessment. No player build was run. Validation scripts and outputs are in `.artifacts/validate-naval-audio-*.cs` and `.artifacts/naval-audio-*-results.txt`.
