# Ship appearance review

This list holds unresolved decisions. The [guide](ShipAppearance.md) explains the recurring checks. Use the [scenario audit](Editor/ShipAppearanceAudit.cs) to refresh counts from disk. When an item is resolved, update the class source and notes, then remove the item or link the correcting commit. Keep the decisions about weapons and visual review separate.

## First Balkan War, 1912–13

The [Cape Helles](../StreamingAssets/NavalCombat/FBH%20-%20The%20Battle%20of%20Cape%20Helles.scen.xml) and [Lemnos](../StreamingAssets/NavalCombat/FBH%20-%20The%20Battle%20of%20Lemnos.scen.xml) scenarios share seven new manual fits across eleven individual ships. The class sources and assumptions are in `graphicParameters`. Editor mesh audits and plan, profile and quarter views cover all seven. They remain unreviewed pending a normal-zoom battle check.

- **Georgios Averof** uses the [early plan](https://commons.wikimedia.org/wiki/File:Giorgios_Averoff_cruiser_diagrams_Brasseys_1923.jpg) and [1913 photograph](https://commons.wikimedia.org/wiki/File:%22Averof%22_in_dark_gray_paint,_c.1913.jpg). Check the submerged end tube separately. The scenario places it aft and the ship sheet puts it forward.
- **Hydra, Spetsai and Psara** share the three-mast rig visible in [NH 94217](https://www.history.navy.mil/our-collections/photography/numerical-list-of-images/nhhc-series/nh-series/NH-94000/NH-94217.html). A dated stern view could settle the chase port and fittings on each sister. **Asar-i Tevfik** uses the [1906 reconstruction](https://myownonpmirror.com/ships/turkey/tu_bb_assari_tevfik.html). Verify the after 12 cm shield and boat skids against a post-refit deck plan.
- **Barbaros Hayreddin and Turgut Reis** retain the scenario's six secondary mounts and three tubes. Reconcile the number and installation of the tubes with the [Ottoman service plan and description](https://myownonpmirror.com/ships/turkey/tu_bb_torgud_reis.html) before changing weapon records.
- **Niki** represents Aspis. **Aetos** represents Leon with five funnels. **Basra** represents Basra and Yarhisar. Look for 1912 close-ups of the destroyer bridges, especially the French-built pair, whose [profile](https://myownonpmirror.com/ships/turkey/tu_dd_samsun.html) is dated 1928. Leon's loaded tubes are a separate scenario decision.

## Battle of Taku Roadstead, 1900

Scope is [BRS – Battle of Taku Roadstead](../StreamingAssets/NavalCombat/BRS%20-%20Battle%20of%20Taku%20Roadstead.scen.xml), the hypothetical scenario, distinct from the historical Taku Forts scenario. The [scenario catalogue](../StreamingAssets/NavalCombat/ScenarioCatalog.json) dates it to 16 June 1900 UTC.

At the audit of revision `ef81f622`, all 33 ships had manual structure replacements across 23 classes. Kasagi was reviewed. Centurion, Rossiya and the following 20 newly authored classes still need individual historical and visual review.

| Group | New appearances awaiting review |
| --- | --- |
| Britain and United States | Alacrity (1898), Orlando, Edgar, Newark (C1) |
| Germany and Austria-Hungary | Gefion, Hertha, Kaiserin Augusta (1897), Zenta |
| Russia and Italy | Sissoi Veliki, Kazarski, Calabria, Lombardia |
| France | Surprise, D'Entrecasteaux, Descartes |
| China | Hai Chi, Hai Yung, Hai Hua, Fei Ying, Fei Ting |

For **Surprise**, the rig and bridge were inferred from sister Zélée. **Kazarski** represents Gaidamak here. **Fei Ying** uses a model reconstruction. Prioritize dated ship-specific views when available. Preserve the distinction between the four stacks on Fei Ying and the pair ahead of Fei Ting's wheelhouse.

### Remaining armament question

The BRS class, visual and starting records now agree on eight single 12 cm guns for Zenta, ten single 4.7-inch guns for each Hai Chi and ten single 100 mm guns for each Descartes. The five affected batteries total 48 barrels. The [1900 plan](https://en.wikipedia.org/wiki/File:Descartes_class_drawing.jpg) places the after sponsons ahead of the mainmast. Check their size and shield shape against a detailed view during visual review.

For **Descartes and Pascal**, verify the 100 mm gun model separately. The current M1889 L/50 matches SEEKRIEG 5, `FRA-CL-LightCruisers.pdf`, pp. 151 and 155. [Navypedia](https://www.navypedia.org/ships/france/fr_cr_descartes.htm) and the [class armament description](https://en.wikipedia.org/wiki/Descartes-class_cruiser#Armament_and_armor) give M1891 L/45. A model change requires checking the associated weapon data.
