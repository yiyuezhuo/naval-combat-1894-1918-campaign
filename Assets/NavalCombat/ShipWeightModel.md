# Required tonnage in the Ship Class Editor

**Required tonnage is the sum of the weights of the current design's components.** Open the **Weight** tab to see required tonnage, the displacement you entered and the difference between them. The breakdown gives the weight of each of ten categories, its share of the total and details for individual gun mounts.

The margin is displacement minus required tonnage. Only a strictly negative margin triggers the orange overweight warning on this tab. The comparison uses unrounded values. The display rounds to one decimal place. You can save an overweight design. Shore batteries are exempt.

The model compares game designs from roughly the late 19th century through the First World War. To match the catalog's imperial units, one ton means one long ton (2,240 lb). The interface uses “tons” and “t”. Historical sources vary in their ton definitions, loading conditions and refit dates. Before interpreting an individual ship's margin, establish which loading condition the comparison represents.

## Worked example

Open **Dreadnought** in the catalog. The model detects steam turbines and estimates a normal fuel load of 934.4 tons. Rounding each component separately can leave a difference of 0.1 ton in the sum.

| Component | Tons | Component | Tons |
| --- | ---: | --- | ---: |
| Hull & fittings | 6,353.6 | Turrets & gun mounts | 2,400.0 |
| Machinery | 1,923.3 | Battery ammunition | 425.0 |
| Fuel | 934.4 | Rapid-fire guns including ammunition | 44.8 |
| Armor | 5,045.8 | Torpedo launchers | 5.0 |
| Miscellaneous | 901.5 | Torpedoes | 8.7 |

The total is **18,042.0 tons** against a catalog displacement of 18,120 tons, leaving **78.0 tons** spare. Clear **Auto** for fuel and enter 4,020 tons, the combined coal and oil capacity in the catalog. Required tonnage rises to **21,127.6 tons**, exceeding the original displacement by **3,007.6 tons**. Only the fuel load changed. Reenable **Auto** to restore the estimate. To compare against full-load displacement, also enter a displacement for that loading condition and check whether automatic dimensions on the **Basic** tab change with it.

The [core entry point](Core/NavalCombatCore/ShipWeightEstimate.cs), `ShipClass.EstimateWeight()`, returns a new result on each call. It leaves the hull, combat parameters and catalog unchanged. Both [optional authoring fields](Core/NavalCombatCore/ShipClassAuthoring.cs) are omitted from XML in automatic mode. **Save As** preserves manual values.

| Field | Meaning |
| --- | --- |
| `authoring.machinery` | Automatic, reciprocating steam engine or steam turbine. A manual choice takes precedence. |
| `authoring.fuelLoadTons` | An empty value uses the normal load. A manual load can be zero. Above a known capacity, the capacity label changes color. The original `coalTons` and `oilTons` stay unchanged. |

## Calculation

The coefficients are game parameters chosen from historical orders of magnitude and the distribution of designs in this catalog. The model uses no ship-name or object-ID adjustments. It estimates miscellaneous weight independently of the remaining tonnage.

### Dimensions and hull

Let L, B and T be length, beam and draft in feet, V the maximum speed in knots, and Y the reference year, defaulting to 1900. The size measure S approximates long tons. The beam-to-draft ratio R reduces sensitivity to differences in how sources report draft. The draft share w is 0.25 for destroyers and torpedo boats and 0.5 for other types.

```text
effective depth = w × T + (1 − w) × B / R
S = L × B × effective depth × K / 35
hull and fittings = H × S
```

A long ton of seawater occupies about 35 cubic feet. K accounts for hull shape, length conventions and the effective depth approximation. It differs from the block coefficient on a ship's plans.

With all three dimensions present and fixed, displacement serves only as the comparison budget. When dimensions are missing and displacement is positive, the model uses `ShipClass.Calculate…FromDisplacementAndType` to fill the gaps without writing the estimates back. If the editor calculates dimensions or crew complement automatically, changing displacement can indirectly change required tonnage.

| Ship type | K | R | H | Normal fuel factor F | Admiralty coefficient C | Base power per ton P |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Early battleship | 0.625 | 2.95 | 0.385 | 0.05 | 275 | 9.5 |
| Other battleship | 0.565 | 2.95 | 0.34 | 0.05 | 275 | 9.5 |
| Battlecruiser | 0.53 | 3.15 | 0.385 | 0.055 | 250 | 10.5 |
| Armored cruiser | 0.49 | 2.70 | 0.41 | 0.08 | 235 | 10.5 |
| Light cruiser or unspecified type | 0.50 | 2.55 | 0.44 | 0.09 | 225 | 13 |
| Destroyer | 0.30 to 0.50 | 2.70 | 0.43 | 0.11 | 155 | 38 |
| Torpedo boat | 0.35 | 3.00 | 0.39 | 0.095 | 155 | 42 |
| Small, slender gunboat | 0.32 | 2.65 | 0.47 | 0.095 | 185 | 28 |
| Other gunboat | 0.46 | 2.65 | 0.53 | 0.095 | 185 | 11 |
| Transport or armed merchant cruiser | 0.27 | 1.50 | 0.52 | 0.10 | 240 | 9 |
| Repair ship | 0.66 | 3.20 | 0.56 | 0.10 | 240 | 9 |

- Ironclads and pre-dreadnoughts use the early battleship profile. Other battleships dated before 1906 also use it unless explicitly classified as dreadnoughts.
- Unprotected cruisers use H = 0.56. Destroyer K varies linearly from 1903 to 1912 and stays at the nearest endpoint outside that range.
- Gunboats with L > 8B and B < 30 feet use the small, slender profile. Profile boundaries and machinery transitions can produce abrupt changes.

### Machinery and fuel

Automatic selection first checks `engineDesc.english`. Terms such as Parsons, turbine and GT indicate steam turbines. VTE, HTE and reciprocating indicate reciprocating engines. When the description gives no recognized type, steam turbines become the default from 1906. An older ship explicitly recorded as VTE can therefore retain its machinery type after a reference year change. The year also affects power per ton continuously. The model makes no distinction between indicated and shaft horsepower or between detailed boiler types.

```text
power proxy = S^(2/3) × V³ / C
technology factor = 1 + 0.014 × clamp(Y − 1905, −30, 15)
power per ton = P × technology factor × machinery factor × small-craft adjustment
machinery weight = power proxy / power per ton
```

The machinery factor is 1 for reciprocating engines and 1.28 for steam turbines. The small-craft adjustment normally equals 1. For destroyers and torpedo boats with S > 0, use `max(0.9, V / (a × S^(1/6)))²`, with a = 9.6 and 9 respectively. This slows the growth of machinery weight with speed in fast small craft.

The power proxy follows the [Admiralty coefficient method in “Shipbuilding”, Encyclopædia Britannica, 11th edition](https://en.wikisource.org/wiki/1911_Encyclop%C3%A6dia_Britannica/Shipbuilding), substituting S for displacement. The tabulated coefficients, small-craft adjustment and rate of technological change are approximations specific to this model.

Automatic fuel load is `min(F × S, known capacity)`. When capacity is unknown the model uses F × S. A positive recorded sum of coal and oil caps the estimate at that sum. Two explicit zeros mean zero capacity. One unknown quantity and one zero leave capacity unknown. A manual load overrides the automatic value. In the catalog sample, 48 records use the unknown-capacity rule. The model does not infer fuel load from range tables.

### Armor, equipment and miscellaneous weight

Only the physical thickness `actualInch` in inches at nine locations contributes to armor weight. Effective thickness `effectInch` and material protection multipliers add no weight. Each location below stands for its physical thickness. The factor 0.0182 approximates long tons of steel per square foot per inch of plate thickness. The area fractions convert representative thicknesses into average coverage across the ship.

```text
A = d × deck + 0.07 × horizontal superstructure + 0.08 × vertical superstructure
    + 0.022 × conning tower + 0.05 × horizontal turret + 0.06 × vertical turret + 0.09 × barbette armor
Belt = 0.245 × main belt + 0.115 × end belt
armor = 0.0182 × L × (B × A + 2 × T × Belt)
```

Protected cruisers use d = 0.30. Other types use 0.46. The armor category includes turret and barbette armor, with areas estimated from overall ship dimensions. The catalog lacks the actual plated area of each mount. Adding or removing mounts changes their structural weight, while armor weight still depends on hull dimensions and the **Armor** tab.

The remaining categories convert weighted game records into tons. These weights serve design balance. Individual component measurements are unavailable.

| Component | Calculation and counting rules |
| --- | --- |
| Turrets & gun mounts | Sum each mount in `mountLocationRecords` order. Each contributes `30 × (shellSizeInch / 6)³ × barrels × mounting factor`. Use 1 for a turret or ordinary mount, 0.6 for a casemate and 0.5 for a fixed mount. |
| Battery ammunition | Multiply the battery's total capacity by shell weight in pounds and a load allowance of 1.4, then divide by 2,240. Only the per-mount breakdown apportions this amount by barrel count. A new battery retains its ammunition weight even before it has mounts. |
| Rapid-fire guns | Add the intact port and starboard counts and multiply by `1.6 × (GetShellSizeInch() / defaultShellSizeInch)³`. This includes an ammunition allowance. Exclude subsequent damage levels. Combat resupply still uses its existing calculation. |
| Torpedo launchers | For each mount record, multiply the tube count by 1 for fixed launchers or 2 for trainable launchers, then sum. |
| Torpedoes | Multiply total sector capacity by the existing core value `ShipClass.torpedoWeightPounds` and divide by 2,240. Count neither reloads nor launchers as additional multipliers. |
| Miscellaneous | `0.04 × S + 0.22 × crew complement` covers spares, provisions and personnel. Transports, armed merchant cruisers and repair ships get an additional `0.20 × S` allowance for cargo or workshop equipment because these classes lack a separate cargo field. |

## Historical comparisons

**Component shares.** In [chapter I, page 3 of *The Modern Warship* (1913)](https://upload.wikimedia.org/wikipedia/commons/3/3e/The_modern_warship_%28IA_modernwarship00attwrich%29.pdf#page=15), Edward L. Attwood reports Philip Watts's weight allocation for a 1905 battleship and distinguishes design coal load from maximum capacity. The table groups mounts, ammunition, rapid-fire guns, launchers and torpedoes under armament. The catalog's 1906 Dreadnought provides a comparison from the adjacent year. Classification differs between the source's equipment and armament categories and the model's miscellaneous and armor categories.

| Share | Hull | Armor | Machinery | Coal or fuel | Armament | Equipment or miscellaneous |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Watts example | 35% | 26% | 10.5% | 5.5% | 19% | 4% |
| Dreadnought model, share of required tonnage | 35.2% | 28.0% | 10.7% | 5.2% | 16.0% | 5.0% |

**Individual ships.** [Table XIV in “Ship”, Encyclopædia Britannica, 11th edition](https://en.wikisource.org/wiki/Page:EB1911_-_Volume_24.djvu/947) lists displacement at design draft, hull weight including armor and backing, and coal aboard. The model uses the original catalog dimensions. Each pair of columns gives the historical value first and the model estimate second, in long tons.

| Ship | Historical displacement | Model total | Historical hull including armor | Model hull and fittings plus armor | Historical coal | Model fuel |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Dreadnought | 17,900 | 18,042.0 | 11,100 | 11,399.4 | 900 | 934.4 |
| Invincible | 17,250 | 17,152.2 | 9,660 | 9,638.2 | 1,000 | 922.6 |

The model totals differ from the historical values by about +0.8% and −0.6% respectively. Hull weights including armor differ by about +2.7% and −0.2%. The source gives lengths of 490 and 530 feet, compared with 520 and 560 feet in the catalog. The measurement conventions may differ. Historical coal and the model's total fuel are also only approximately comparable. Catalog displacements are 18,120 and 17,420 tons, which explains why the errors in the next section differ from this comparison.

**Small-ship machinery.** [Table II in *Engineering*, 21 April 1950](https://graces-guide-s3-live.s3.amazonaws.com/gracesguide/6/60/Engineering-19500421.pdf#page=29) gives Acheron (1911) a trial power of 14,000 shaft horsepower and a machinery weight of 47.0 lb per shaft horsepower. Multiplying and dividing by 2,240 gives 293.75 long tons. The model estimates 279.4 tons of machinery for the catalog's `Acheron (1912)`, about 4.9% lower. The year and trial conditions differ. These sources helped set or check the scale of the parameters. Accuracy can vary substantially between components.

## Catalog evaluation

The 2026-12-15 snapshot of [ShipClasses.xml](../StreamingAssets/NavalCombat/ShipClasses.xml) contained 529 entries. Excluding 9 shore batteries left 520 entries with positive displacement and complete length, beam and draft data, spanning reference years 1868 to 1918. All used automatic machinery selection and normal fuel load. Each entry had equal weight, including sister ships, refits and ammunition variants. **The same records informed coefficient selection, so the results measure fit within this catalog.** Variants give common classes more influence on the averages. The 520 entries cannot be treated as independent validation trials.

The error for each entry is `100 × (required tonnage − catalog displacement) / catalog displacement`. A positive error triggers the overweight warning. Bias is the signed mean error. The absolute-error columns take the absolute value before computing the mean or median. The last three columns count entries.

| Ship type | Count | Bias | Mean absolute error | Median absolute error | Within ±10% | Within ±20% | Overweight |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| **All** | **520** | **−1.8%** | **8.8%** | **6.8%** | **356** | **473** | **216** |
| Light cruiser | 140 | −2.6% | 8.6% | 6.7% | 93 | 126 | 60 |
| Destroyer | 112 | −0.1% | 8.9% | 7.9% | 79 | 107 | 50 |
| Battleship | 108 | −3.8% | 7.5% | 5.4% | 83 | 98 | 37 |
| Armored cruiser | 61 | −0.9% | 8.1% | 4.7% | 42 | 55 | 28 |
| Torpedo boat | 35 | +1.7% | 14.1% | 11.5% | 14 | 29 | 15 |
| Battlecruiser | 26 | +2.7% | 5.0% | 3.3% | 22 | 26 | 12 |
| Gunboat | 21 | −3.8% | 11.5% | 9.0% | 11 | 19 | 9 |
| Transport | 12 | −9.8% | 15.5% | 7.5% | 9 | 9 | 3 |
| Armed merchant cruiser | 3 | −2.7% | 11.9% | 13.8% | 1 | 2 | 2 |
| Repair ship | 2 | −3.3% | 3.3% | 3.3% | 2 | 2 | 0 |

Of the 216 overweight warnings, 150 exceeded displacement by at most 10% and 18 exceeded it by more than 20%. For a historical design with an orange warning, check dimensions, load conditions and component assumptions first. A close total can also result from errors canceling each other out.

| Record | Catalog tons | Required tons | Error | Interpretation |
| --- | ---: | ---: | ---: | --- |
| Dreadnought | 18,120 | 18,042.0 | −0.4% | Changing fuel load alone can turn a positive margin into an overload. |
| Invincible | 17,420 | 17,152.2 | −1.5% | Compared with Dreadnought, machinery rises to 3,289.6 tons and armor falls to 3,180.0 tons. |
| Mikasa | 15,140 | 13,690.5 | −9.6% | The estimate falls short by about 1,450 tons. Detailed pre-dreadnought armor coverage and fittings data are missing. |
| Yoshino | 4,150 | 4,642.8 | +11.9% | Machinery accounts for 27.8% of the estimate, making it sensitive to maximum speed and engine type. |
| Schichau 78 t | 78 | 110.9 | +42.1% | Hull and machinery alone total 85.5 tons. Small craft amplify errors in dimensions and lightweight construction assumptions. |
| Cao Jiang | 3,000 | 817.9 | −72.7% | Both this ship and the generic transport have a displacement of 3,000 tons and a draft of 29 feet. Their lengths are 156.67 and 325 feet respectively. The recorded dimensions and uniform cargo allowance do little to explain this displacement. |

### Reproducing the results

After Unity finishes compiling scripts, run this test from the project root. It references the Unity-compiled assemblies and reads a copy of the catalog. It reports grouped statistics and individual ship results in descending order of absolute percentage error.

```powershell
dotnet test Tools/NavalCombat/Tests/NavalCombat.Tests.csproj --filter FullyQualifiedName~ShipWeightTests.CatalogComparison --logger "console;verbosity=detailed"
```

[ShipWeightTests.cs](../../Tools/NavalCombat/Tests/ShipWeightTests.cs) also covers the strict overweight threshold, capacity versus load, mount counts, automatic machinery selection and XML round trips. To check UI warnings, machinery changes and saving and reopening designs, run [`ShipyardValidation.Run()`](Editor/ShipyardValidation.cs) in Play Mode in the `ShipClassEditor` scene. The save test uses a temporary ship catalog.
