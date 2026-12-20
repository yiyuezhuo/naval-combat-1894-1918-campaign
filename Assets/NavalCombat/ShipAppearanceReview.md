# Ship appearance review

This list holds unresolved decisions. The [guide](ShipAppearance.md) explains the recurring checks. Use the [scenario audit](Editor/ShipAppearanceAudit.cs) to refresh counts from disk. When an item is resolved, update the class source and notes, then remove the item or link the correcting commit. Keep the decisions about weapons and visual review separate.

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
