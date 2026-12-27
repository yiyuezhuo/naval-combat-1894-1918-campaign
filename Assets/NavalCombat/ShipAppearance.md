# Historical ship appearance

Use this guide when adding an appearance, reviewing an existing model or changing the procedural generator. Use the [review list](ShipAppearanceReview.md) for open questions and the [ship editor notes](README.md#ship-class-editor) for controls. These are project conventions. A dated view of the actual ship can justify a different solution.

## Establish the fit before drawing

1. Identify the scenario date, named ship, class ID and reference year. Follow `ShipLog.namedShipObjectId` → `NamedShip.shipClassObjectId` → `ShipClass.objectId`. Count distinct classes and individual ships separately. The scenario can use a sister ship, a translated name or a different year from the catalogue entry. Check other uses of that class before changing it.
2. Compare other versions of the same hull. Carry well-supported features across refits unless the evidence shows a change. Check **Yoshino / Yoshino (1901)**, **Naniwa / Naniwa (1903)** and **Matsushima / Matsushima (1902)** for precedents. Remap gun overrides to the destination records. Do not copy IDs between batteries or assume that identical hulls have identical weapons.
3. Use contemporary plan and profile views for proportions, longitudinal stations and deck breaks. Check oblique and end-on photos for supporting posts, enclosed spaces, the front of the bridge, tumblehome and the actual refit. A side silhouette can hide a passage, two adjacent guns or open space under a platform. Compare both sides when possible.
4. Use museum models, reconstructions and paintings to interpret obscured features. Record whether a detail comes from a sister, a later refit or an artist. A restored ship may show several eras. For example, a box illustration marked *Shirakumo 1944* depicts a different ship from the 1902 destroyer. A single deck colour in a drawing does not establish the underlying material.
5. Spend the extra research time before applying a template to a batch. Where views conflict, record the chosen interpretation, the alternative and what evidence would settle it. Leave unsupported minor details out.

### Sources that can disappear between sessions

- In [ShipClasses.xml](../StreamingAssets/NavalCombat/ShipClasses.xml), inspect the class remark, portrait, plan and `graphicParameters.source` and `notes`. Some older notes predate subsequent corrections. A reference to a supplied illustration may be the only trace of a chat attachment.
- For the First Sino-Japanese War, the local illustrated reference is 吴欲贤, 《甲午海战3D图鉴》. One known copy is `%USERPROFILE%/Downloads/甲午海战3D图鉴 (吴欲贤).pdf`. Record the ship, view and page when using it. It is a reconstruction.
- Local SEEKRIEG 5 (SK5) ship sheets were found under `D:/wargame_pdf/SK5/`. Use the sheet for the individual vessel and date. Compare the printed battery total, position diagram and ammunition per gun. Diagram numbers can identify stations or groups. Never infer a twin mounting from a nearby numeral alone. SK5 helps explain game data. Check historical sources separately.
- Those local files and `AgentPreview/` are optional and machine-specific. Do not depend on old scratch scripts, clipboard paths or generated images. Do not commit copies of the books or review renders.
- Record the title, date, page or stable URL and relevant view in `graphicParameters.source`. In `notes`, explain the visible choice and remaining uncertainty. For example, a bow photograph may show the tower and open supports under a platform while the number of posts on the far side is inferred by symmetry.

## What to look for in the model

| Question | Judgment and examples in the catalogue |
| --- | --- |
| Where does the battery meet the hull? | Check the edge in plan. **Mikasa**, **Peresviet** and **Fuji** illustrate different full-width sections. Bind only the appropriate intervals with `followHull`. **Poltava** needs usable deck outboard of the narrower central house. |
| Does the hull narrow as it rises? | Use hull sections for a continuous inward slope. **Tsessarevitch** and **Borodino** show how to keep a broad waterline while varying the upper outline. A narrower vertical box on a wide deck creates a false ledge. |
| Where do the end decks stop? | Follow the stem and stern to the tips where the reference shows continuous raised decking. Inspect **Ting Yuen** and **Matsushima** from above and at a low angle. A short uncovered wedge can read as a sunken deck. |
| Is the bridge open underneath? | Distinguish a deckhouse, armoured conning tower, glazed wheelhouse and open flying bridge. On **Retvizan** the upper platform rests on a forward tower and posts. On **Shikishima** the forward house should read separately from the central structure. Keep visible air between levels. |
| Where are the windows and people? | On **Asahi** and **Kasagi** bring the front windows to the leading edge where shown. A usable roof gets a rail. **Novik** puts the wheelhouse below the open platform. Do not add an exposed helm or after bridge without evidence. |
| What actually supports the wings? | Prefer vertical posts under long overhangs, including the forward face. Check both ends of each post in 3D. Allow clearance around the tower, stair and gun arcs. **Ting Yuen** has an asymmetric flying bridge over staggered turrets, with the conning tower between them. |
| Rail, solid wall or gun platform? | Use a solid bulwark where plating obscures the deck edge. Break it locally at a gun and project a rounded sponson where appropriate. Compare **Akitsushima** and **Naniwa**. Check that the gun has a floor and the muzzle clears the wall. |
| What sets the gun height? | Inspect the local supporting deck and barbette. **Dreadnought** is a useful check for false elevation of wing turrets. Distinguish a flat shield, an open-ended hood, a casemate and an enclosed turret. Check barrel exposure and the gap to the bridge. |
| How should small craft read? | Compare **Puilki** and **Akatsuki II** for a low open station, turtleback and compact fittings. Distinguish painted steel, non-slip surfaces, linoleum and wood. Keep the rounded bow separate from the working deck. Verify the tips and platform tops for accidental wood. |
| What is visible at play distance? | Preserve number, spacing and rake of stacks, mast thickness, fighting tops, silhouette and boat stowage first. Add supported boats and sparse fittings that explain the reference. Check for stray struts, duplicated rails, coplanar flashing and gear crossing a gun or torpedo tube. |

## Authoring and data boundaries

- The [layout types](Core/NavalCombatCore/ShipClassGraphicLayout.cs) define the units. In plan, +X is starboard and +Y is forward. Use fractions of beam and length. Structure XY offsets are relative to the parent centre with ship-wide units. Outline coordinates instead use the structure's own dimensions. Fitting dimensions and offsets are in metres. Structure Z is above the parent roof, the deck when attached, or the waterline for legacy absolute placement.
- For a complete manual structure set, use `replaceStructures`, stable structure IDs, valid parent links and an intentional `mainBridgeId` for the observation point. Check inherited automatic elements when making a partial change. Prefer existing hull binding, `insetMeters`, `bulwarkHeight`, `sponsonProjection` and hull outlines over tracing a second, nearly identical hull edge by hand.
- Gun positions in `graphicParameters.mounts` refer to **both** `batteryId` and `mountRecordId`. Inspect the resolved Z in the [layout builder](Core/NavalCombatCore/ShipGraphicLayoutBuilder.cs). Automatic height considers supporting structures and turret bases. Manual gun Z is measured from the waterline. Do not raise a whole battery to hide a collision. Preserve torpedo installation and firing arcs when repositioning a visual.
- Separate appearance from combat corrections. Check the class mount, the scenario's `batteryStatus/mountStatus`, then the rendered part. Count mounts and barrels separately. A change to `barrels` affects firepower. A change to `mountLocation` can affect arcs. When only appearance is requested, record discrepancies in the review list and keep combat data intact.
- When a weapon correction is authorized, check every named ship sharing the class and every affected scenario. Preserve surviving IDs and damage states. Verify ammunition separately and remove any stale visual or status references. For an authorized class merge, update current references directly. This project is in development and past merges did not require a save migration layer.
- For procedural improvements, compare a reviewed ship against a copy with its visual overrides cleared, including torpedo overrides. Then test another ship of similar era, role and size. Keep the source class untouched. Prefer a shared rule for a repeated structural relationship. A unique refit belongs in the ship data.
- For colour issues, check the surface role, lighting, shadows and [paint mode](Runtime/NavalPaintPreferences.cs) separately. Enhanced uses an approximate national transition year. Compare matching year and owner in the editor and battle. Keep deck finish independent of hull paint.

### Aegean fleet colours, 1891–1913

In Enhanced mode the scenario or campaign year takes priority over the design year. The thresholds below represent fleet practice to the nearest useful year. Individual refits differed. Monochrome photographs establish contrast and paint boundaries. The hues, funnel rims and small differences between navies are interpretations.

- **Greece, before 1911.** [Hydra, photographed by 1892](https://commons.wikimedia.org/wiki/File:Greek_ironclad_Hydra_NH_94217.jpg) and [a sister around 1905](https://www.searchculture.gr/aggregator/edm/ELIA/000100-22_447361?language=en) support a dark hull and light upperworks. The renderer uses black, cool white and buff funnels with dark rims. [Olsen's 1902 view of Psara at Copenhagen](https://commons.wikimedia.org/wiki/File:Christian_Benjamin_Olsen_-_Det_gr%C3%A6ske_panserskib_Psara_p%C3%A5_K%C3%B8benhavns_rhed_-_1902.png) shows buff funnels and a light hull during that visit. Leave that hull colour specific to the visit.
- **Greece, 1911 onward.** The [arrival of Averof](https://averof.hellenicnavy.gr/en/1-september-1911-the-day-georgios-averof-arrived-in-greece/) anchors the estimated switch. No fleet repaint order was located. Use a uniform medium-dark grey on vertical surfaces, including funnels and masts, based on [Averof around 1913](https://commons.wikimedia.org/wiki/File:%22Averof%22_in_dark_gray_paint,_c.1913.jpg) and the [Balkan Wars painting notes](https://thomoshole.wordpress.com/2009/09/15/16000th-ship-painting-part-3-1-the-greeks/).
- **Ottoman Empire, before 1909.** Use black, warm white and yellow ochre for older ships. The [photographs of Hamidiye, Mecidiye, Mesudiye and Peleng-i Derya](https://www.gmboardgames.com/blog/en/painting-guide-for-ships/) show considerable variation. The plain light grey of the 1903–08 battleship and cruiser fits extrapolates from Hamidiye and the rebuilt Mesudiye. A 1903 ship still in service in 1912 uses its 1912 colours.
- **Ottoman Empire, 1909 onward.** The same guide dates the start of standardisation to 1909. The [two former German battleships](https://naval-encyclopedia.com/ww1/turkish-navy.php) received khaki on transfer in 1910. Use pale, muted khaki up to the narrow dark funnel rims, consistent with [Mal Wright's account of later practice](https://www.gwpda.org/naval/s1200000.htm). Later German-influenced grey repaints need ship-specific evidence.
- **Destroyers and torpedo boats.** Keep the small craft dark across both periods. [Balkan Wars modelling notes](https://thomoshole.wordpress.com/tag/balkan-wars/) describe Greek black and Ottoman black or chocolate brown. Use charcoal and brown-black respectively. The Ottoman shade on each vessel and the dates of later khaki repaints remain uncertain. Deck material, red bottoms, auxiliary ships and shore batteries keep their existing treatment.

For a check, compare Cape Helles (1912) and Lemnos (1913) with the shipyard set to the same navy and year. Both battles have four grey and four khaki ships and four neutral forts. Lemnos adds two dark destroyers on each side. The early colours on a later model in Early mode are illustrative.

## Automatic layout templates

In the shipyard, open **Appearance → Layout template**. Automatic shows the resolved family. Choose a family to pin the layout, or General purpose for the generic house and gun spacing. A pinned choice counts as an appearance edit. Returning to Automatic removes just that choice. Existing XML without `graphicParameters.layoutTemplate` uses Automatic.

The [selector and preferred stations](Core/NavalCombatCore/ShipGraphicLayoutBuilder.Templates.cs) use the largest mounted calibre across batteries, firing sectors, links, type and year. [DefaultStructures](Core/NavalCombatCore/ShipGraphicLayoutBuilder.cs) builds editable decks, bridges, masts and funnels around those stations. A centreline gun amidships takes priority over a linked end pair, so a ship like Fusō retains both the middle wells and the elevated end guns. The two echelon variants approximate different longitudinal positions and hands. Cross-deck fire alone cannot identify the leading side. Funnel count, bridge location and deck breaks are estimates.

Choose the template before customizing the structures. Customizing copies the current structures and keeps the preference for automatic mounts. Resetting structures makes the selector available again. Explicit mount positions, heights and torpedo settings retain their existing precedence. A template leaves battery records, firing arcs and magazine data untouched.

For regression checks, run `ShipLayoutTemplateTests` against the Unity-compiled assemblies and inspect the same classes with all appearance overrides cleared. Check that a raised end deck supports launchers, a bridge wing does not carry a heavy barbette, and the full-width battery supports its upper row of ports. Compare the generated model before and after making the structures editable.

## Automatic weapon clearance

The [clearance pass](Core/NavalCombatCore/ShipGraphicLayoutBuilder.Clearance.cs) runs after structures and weapons have been resolved. Manual positions reserve space first. A ship with custom superstructures may still have automatic guns or launchers. The shipyard lists unresolved positions and rest angles below the preview. Gun numbers are one-based battery and mount indices. Launcher numbers follow the torpedo records. Warnings leave the records available for editing.

Check the weapon at rest in plan and in 3D. Side casemates intentionally intersect the shell. For automatic wing pairs the inferred housing can shrink by up to 25% to fit the tapered deck. Explicit dimensions take precedence. The checks use footprints and barrel paths at rest. They do not simulate motion through the entire firing arc or collisions with individual fittings.

## Masts and rigging

In the shipyard, select a mast under Appearance. Each list is optional and independent. Select an entry to highlight it in the preview. Dimensions in [ShipMast.cs](Core/NavalCombatCore/ShipMast.cs) are metres, including diameters and the full span of a yard.

- `mastSections` stacks tapered sections from the foot upwards. Each section has a vertical height and two diameters. The sum sets the resolved height, including the reference height for attached platforms. Retain a deck child for a fighting top and use a negative Z offset from the masthead. Use the pole style for full control of platforms.
- `yards` places spars at heights above the foot. Zero degrees runs athwartships. Positive angles turn the starboard end aft. A zero tip diameter keeps the centre diameter. Shortening a mast hides yards above its head until they fit again.
- `rigging` stores two endpoints per line. Z is height above the foot, X points starboard and Y points forward from the raked axis at that Z. Sag is the drop at midspan. Enter a stay between masts only once. The endpoints move with their owning mast. Recheck them when moving the other mast or changing a yard. Hide fittings also hides these lines. Use rigid strut fittings for gaffs, spreaders and braces.
- Empty lists restore the respective legacy settings for dimensions, the single yard at 70% height and automatic rigging. An authored rig replaces automatic shrouds and any automatic connection to an adjacent mast. Mirroring reverses the yard angles and the X coordinates of both line ends.

Run [ShipStructureValidation](Editor/ShipStructureValidation.cs) in the ShipClassEditor scene in Play Mode to exercise mast editing, geometry, mirroring and XML round trips. Check the plan and the main battle camera as well as the shipyard preview.

## Review and verification

The [status logic](Core/NavalCombatCore/ShipClassAuthoring.cs) treats even a torpedo-only override as manual input. Report the following separately.

| Status | Meaning for this workflow |
| --- | --- |
| `Procedural` | No recognized visual overrides. |
| `Unreviewed` | Some overrides, no review timestamp. May be a single local change or an entire authored model. Inspect `replaceStructures`, actual structures and gun coverage. |
| `Reviewed` | The current appearance has undergone a deliberate historical and visual pass. Record UTC through the editor's review action. Batch generation and a clean mesh check alone do not establish review. |

[ShipClassEditing](Application/Editing/ShipClassEditing.cs) clears a prior review when its render snapshot changes. Direct XML changes bypass that check. Reassess the timestamp on a changed appearance and clear a stale review unless the revised fit was reviewed again.

Run the [scenario audit](Editor/ShipAppearanceAudit.cs) in the Unity Editor from the project root. It reads saved data without switching scenes or replacing the current game. This PowerShell example uses the Unity Pipeline CLI.

```powershell
unity command script eval --project-path . 'return NavalCombat.Unity.Editor.ShipAppearanceAudit.Run("BRS - Battle of Taku Roadstead.scen.xml", true);'
```

Use a scenario filename under `Assets/StreamingAssets/NavalCombat/`. Omit the second argument for a text-only report. The optional export writes one shipyard plan per class to `AgentPreview/ShipAppearance/<scenario>/`. The report includes class and ship counts, class IDs, review state, replacement flag, gun overrides and catalogue battery totals. It also checks layout warnings, bridge linkage, gun counts and mesh validity. It cannot confirm historical accuracy or detect every intersection. It does not reconcile saved damage or ammunition.

Before marking a fit reviewed, inspect the plan, broadside, bow and stern quarters in the ship editor. Check the model in battle at normal zoom. Compare both sides, every deck break, bridge supports, upper platform access, muzzle clearance and launcher positions. Capture review images only in `AgentPreview/<task>/`. Confirm the XML diff is scoped to the intended classes and fields, update source notes, and resolve or carry forward open questions.
