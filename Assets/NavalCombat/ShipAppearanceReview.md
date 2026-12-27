# Ship appearance review

This list holds unresolved decisions. The [guide](ShipAppearance.md) explains the recurring checks. Use the [scenario audit](Editor/ShipAppearanceAudit.cs) to refresh counts from disk. When an item is resolved, update the class source and notes, then remove the item or link the correcting commit. Keep the decisions about weapons and visual review separate.

## Pre-dreadnoughts

- **Evstafi (1914)** — [Kuznetsov](https://military.wikireading.ru/17827) gives 2,160 rounds, six rounds per minute and a range of 61 cables for the [twelve 152 mm guns](https://en.wikipedia.org/wiki/Evstafi-class_battleship#Armament) absent from SK5 p. 177. The lower casemates now use the existing 152 mm/45 M1892 light-shell table and the ship's 203 mm fire control. Check these estimates if a ship-specific fire-control or ammunition record becomes available.
- **Pelayo (1897)** — Use the nine-gun refit for the completed configuration. [Todoavante](https://www.todoavante.es/index.php?title=Pelayo_(1888)) reports that the artillery change was unfinished on 7 April 1898. The [Spanish account of the 1904 squadron](https://www.xn--elespaoldigital-3qb.com/1904-la-escuadra-de-instruccion-en-la-coruna/) places the reduction from seven tubes to three in 1904, consistent with SK5 pp. 3 and 5. The [English summary](https://en.wikipedia.org/wiki/Spanish_battleship_Pelayo) gives six 356 mm tubes after reconstruction. Keep the seven SK5 tubes and 15 torpedoes pending a dated installation drawing or inventory. The 38 cm model also needs confirmation.
- **Bouvet (1907) and Charlemagne (1899)** — The guns now follow [Bouvet's eight single turrets](https://www.ospreypublishing.com/uk/discover/osprey-publishing/machine-of-the-month/the-battleship-bouvet/) and [Charlemagne's split battery](https://www.navypedia.org/ships/france/fr_bb_charlemagne.htm). Check the estimated forward limits for Bouvet against a contemporary training diagram. On Charlemagne, [accounts differ on the 100 mm shields](https://fr.wikipedia.org/wiki/Classe_Charlemagne). Verify the open-backed shield appearance against a dated close view.

## Yalu with foreign purchases, 17 September 1894

All 28 classes in [SJS – Battle of Yalu River (Beiyang with foreign ships)](../StreamingAssets/NavalCombat/SJS%20-%20Battle%20of%20Yalu%20River%20%28Beiyang%20with%20foreign%20ships%29.scen.xml) now have manual appearances. The eight Chilean and Argentine fits cover ten of the 36 ships. All eight passed the scenario mesh audit and shipyard and battle checks. Keep the following items open for individual review.

- **Capitán Prat** carries four twin 120 mm turrets in both the catalogue and the scenario, with 1,440 rounds (180 per gun). The model designation still needs checking. The catalogue uses M1891, SEEKRIEG 5 CHL-BB-CapitanPratClass1893 p. 1 lists M1887 and [Navypedia](https://navypedia.org/ships/chile/chi_bb_capitan_prat.htm) lists M1890.
- **Blanco Encalada** uses [Engineering, 4 August 1899, figs 6 and 7](https://shipphotos.net/militaryPhotos/engineering/misc/elswick%20cruisers.pdf). **Esmeralda** uses [the 1885 plan](https://commons.wikimedia.org/wiki/File:Chilean_cruiser_Esmeralda_main_and_gun_deck_plan.png) and the [Chilean ship photographs](https://www.tynebuiltships.co.uk/E-Ships/Esmeralda1884.html). Check end shields and torpedo port heights against detailed sections. The fixed tubes on these two ships and Prat and Errázuriz retain automatic placement.
- **Presidente Errázuriz and Presidente Pinto** share the single funnel and two levels of fighting tops in the [early views](https://naval-encyclopedia.com/ww1/chile/presidente-pinto-class-cruisers.php). **Almirante Lynch and Almirante Condell** share the early gunboat fit. Check differences in boat stowage and the exact light-gun and deck-tube positions. Lynch's three 76 mm and four smaller pedestal guns illustrate the existing aggregate rapid-fire batteries.
- **Veinticinco de Mayo** uses the [Jane plan and Elswick photo](https://naval-encyclopedia.com/wp-content/uploads/2023/06/9deJulioy25deMayo_Janes.jpg). **Nueve de Julio** follows [Brassey 1894](https://naval-encyclopedia.com/wp-content/uploads/2023/06/Nueve_de_Julio_Brasseys_Naval_Annual_1894.png), including the large forward sponson on each side. Check the axes of the above-water tube ports and any changes to the tops. **Almirante Brown** uses the [early rig and battery drawing](https://commons.wikimedia.org/wiki/File:ARA_Almirante_Brown_line-drawing_2.png). The precise chase port sills and the rig carried in September 1894 are uncertain.

## Pacific Fleet in the First Sino-Japanese War, 17 September 1894

All nine ships in [SJS](../StreamingAssets/NavalCombat/SJS%20-%20Pacific%20Fleet%20in%20the%20First%20Sino-Japanese%20War.scen.xml) have manual structures and gun positions. The four early Russian cruiser fits passed the Editor mesh audit and shipyard and battle checks. Their class sources and visual assumptions are in `graphicParameters`. Preserve the distinction between the early batteries and the later Nakhimov and Monomakh classes.

- **Admiral Nakhimov (1887)** now carries ten 152 mm guns as listed by [Suliga](https://military.wikireading.ru/21539) and SK5 RUS-CA p. 32. SJS loads 150 rounds per gun. The middle casemates inherit different arcs on the two sides. Check the port overrides against a firing diagram. The September 1894 fit uses the [1893 Toulon view](https://navsource.narod.ru/photos/02/010/02010012.jpg) with topgallants up and sails stowed. [Arbuzov](https://djvu.online/file/jLcbgF96xUgNg) gives the masthead heights above deck and the lower and topsail yard lengths. The [April 1895 report](https://military.wikireading.ru/20379) describes lowering and raising the upper spars, so the [Chefoo view](https://navsource.narod.ru/photos/02/010/02010026.jpg) alone cannot establish a removal date. Check the exact state on 17 September, the heights and angles of the yards, the topgallant spans, the short [replacement bowsprit](https://military.wikireading.ru/21546) and the individual leads of the running rigging against a dated photograph or rigging plan.
- **Pamiat Azova (1890)** has the twelve broadside 152 mm guns in SK5 RUS-CA p. 36. [Melnikov, appendix 3](https://wunderwaffe.narod.ru/Magazine/BKM/Pamat_Azova/13.htm) also describes a bow chaser. Check whether it was carried in September 1894.
- **Vladimir Monomakh (1883)** retains its original battery. Check the 203 mm and 152 mm model designations against SK5 RUS-CA p. 28 and contemporary records. The [1894 plate](https://commons.wikimedia.org/wiki/File:Vladimir_Monomakh_-_Brassey%27s_Naval_Annual_1894.png) and [armament summary](https://en.wikipedia.org/wiki/Russian_cruiser_Vladimir_Monomakh) differ on the aftermost 152 mm station.
- **Admiral Kornilov (1888)** has asymmetric forward and after firing-sector labels despite a [symmetrical plan](https://miniflot.ru/plans/PAR_PAR/AdmKorn/AdmKorn2.png). Also check the six side tube records against the [description of two end tubes and four broadside tubes](https://military.wikireading.ru/amp26750). Torpedo installations remain automatic on all four ships. Check the above-water openings separately, especially on Nakhimov and Monomakh.

## Admiral Nakhimov after the 1898-99 refit

RJH and RJS use the 1900 class through the named ship Admiral Nakhimov (1903). [Arbuzov](https://military.wikireading.ru/20382) records the decision to retain the 203 mm and 152 mm guns. [Suliga](https://military.wikireading.ru/21539) explains why the 152 mm barrels can disappear behind the ports in photographs. The 1900 model shows all ten run out. Both scenarios use the early game allowance of 150 rounds per gun, divided equally between AP and Common. SK5 RUS-CA p. 34 omits the entire battery. Check the allowance and split against a 1904 or 1905 ammunition return. The same midship sector question as for 1887 applies here.

The [1904 port view](https://navsource.narod.ru/photos/02/010/02010019.jpg) helps locate the fighting tops and the bridge over the wing guns. Check the light gun and searchlight stations and the heights of the three above-water tube openings against a post-refit deck plan.

## Imperator Nicolai I at Tsushima

The May 1904 Six-Six Fleet scenario and May 1905 Tsushima share the 1901 class and the same named ship. The 1901 model shows the lower quarterdeck and single gallery after the training refit. [Melnikov's account](https://tsushima.su/RU/libru/i/Page_6/page_13/melnikov-nicolay1/) dates the after navigating house, rangefinder bridge, closure of the torpedo ports and an additional 152 mm gun to preparations for the 1905 voyage. Check the late fit against a dated plan before splitting the Tsushima version. Reconcile torpedo availability, aft gun arcs, ammunition and scenario damage records separately from the appearance.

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
