# Fleet AI and the Jutland checks

## Scenario controls

The manoeuvre AI groups nearby battleship divisions into a battle line. Battlecruisers can form a separate fast line. The original order of battle, individual follow links, command permissions and fire control stay in effect. The line controls division leaders. A manual division, an explicitly assigned screen or a torpedo mission keeps its own helm.

- Leave `ShipGroup.battleLineId` empty for automatic grouping. Neighbouring leaders must be the same ship type, within 8,000 yards, within 40 degrees of heading and within 5 knots of design speed. A chain of neighbours may stretch further. The nearest assignment up the group hierarchy takes priority.
- Give cooperating groups the same nonempty `battleLineId` to override the proximity and compatibility checks. Use `Independent` to keep a group out of automatic lines.
- Set `fleetWithdrawalPoint` on a side's root group to direct retreat to a geographic exit. Without one, the AI projects an exit 60,000 yards away from the observed threat. Each local enemy contributes a unit bearing weighted by the same tonnage and speed estimate used for local pressure. If the bearings nearly cancel, the nearest local opponent determines the direction. The fleet maintains its outbound course beyond the point. The existing battle conclusion rules still apply.

Example scenario fields on the relevant ShipGroup nodes

```xml
<battleLineId>MainBody</battleLineId>
```

```xml
<fleetWithdrawalPoint>
  <LatDeg>58.3</LatDeg>
  <LonDeg>5.5</LonDeg>
</fleetWithdrawalPoint>
```

No Jutland-specific IDs or times are required. The Jutland scenario uses the automatic rules.

## Decisions

[BattleLine.cs](../../Assets/NavalCombat/Core/NavalCombatCore/BattleLine.cs) compares the longitudinal and transverse spread of division heads. Abreast columns cruise together and deploy on the more distant wing when an identified target is within 24,500 yards. The turn rate accounts for the slowest leader. A seven-minute deployment window gives the rear room to form up. A fleet already in line proceeds directly to station keeping. Division heads steer along the van's sampled wake and adjust speed for along-track error and clearance. The nominal gap between divisions is 800 yards. Differences between van and rear heading are expected through a bend.

[FleetCommand.cs](../../Assets/NavalCombat/Core/NavalCombatCore/FleetCommand.cs) checks stations at approximately 15-second intervals and on planning ticks. A ship at least 3 knots short of planned speed for 120 seconds can fall astern. After recovering it can rejoin behind its division. The plan uses design speed before casualties constrain the formation.

Automatic battleship, battlecruiser and cruiser formations release ships at 50% structural damage, at 35% with significant propulsion, steering or main battery impairment, or with no serviceable main guns and at least 10% damage. Severe flooding, fire severity of at least 80 or damage of at least 68% triggers emergency withdrawal. The ship clears the column on the unengaged side for two minutes and then withdraws. Escalation preserves the original turn and departure time. Manual ships retain the existing compulsory release at 4 knots of maximum speed or less.

### Fleet assessment

The AI records opening effective strength, including scenario damage. Capital strength uses displacement, remaining structure, usable main guns and attainable speed. Ships that have left the line contribute zero. Cruiser-only actions use cruisers. The percentage lost refers to this estimate of combat power. The assessment runs every two simulated minutes.

- **Losses.** At least 15% of opening strength must be lost. Losing 30% of opening strength, having a third of the force unavailable and losing 12% of opening strength within ten minutes are alternative signs of depletion. All three together still count as one condition.
- **Local pressure.** Within 30,000 yards of the assessment ship, compare operational capital ships using the same displacement and speed calculation for both sides. A stopped ship contributes half its tonnage and a ship at design speed minus two knots contributes all of it. A ship out of line can still fire locally. Enemy contacts must be visible. The AI does not inspect enemy damage, orders or ammunition.
- **Enemy movement.** Compare consecutive positions of the same visible ships from a fixed reference point for each interval. This removes the effect of friendly motion. At least 60% of local enemy tonnage must move away at a radial speed of at least five knots for two consecutive intervals. New, interrupted or stale contacts cannot contribute to that evidence. On confirmation the fleet cancels tentative withdrawal and battle lines steer a closer intercept when outside the chosen engagement range.
- **Temporary disengagement.** Two consecutive assessments with depletion and local strength below 85% of the opponent's order a turn away. The line stays together and its van can turn up to 30 degrees per assessment. The fleet resumes normal manoeuvres if depletion clears, the balance returns to parity, local opponents disappear or enemy separation is confirmed.
- **General withdrawal.** If pressure persists for six minutes of temporary disengagement, the fleet withdraws. One fresh observation of separation delays commitment for confirmation. At 55% lost the fleet withdraws immediately on assessment, including when the enemy is retiring. Automatic divisions steer parallel withdrawal courses and the gunnery solver remains active. A confirmed withdrawal stays in force after contact is lost and when loading older saves.

The damage chart resolves numeric `102` from the warship tables and additional rolls. The legacy spelling `DE102` uses the same primary barbette handler.

## Engagement policy

[GunEngagement.cs](../../Assets/NavalCombat/Core/NavalCombatCore/GunEngagement.cs) selects a manoeuvre reference from contacts available to the side. A visible patrol assignment takes precedence. Distance penalties of 2,000 yards for light cruisers, 12,000 for torpedo craft and 20,000 for other non-line contacts keep a nearby auxiliary from defining the gun duel. A formed line retains its preference for enemy battle divisions. Individual gun and torpedo assignments remain independent of these helm references.

On each two-minute planning tick, build four directional curves with twelve distance samples per available battery. The existing firepower projection prices available mounts, ammunition, doctrine, firing arcs, directors, target speed, rate of fire and expected damage against the observed design at broad aspect. Visibility caps the curves with fog on. The planner uses the opposing design’s nominal reach, without querying its magazines or damage. Each trial uses the next distance sample for each gun and blends adjacent cardinal bearings. A gun outside its limit contributes zero.

For each hull measure the farthest positive sample and the distance retaining 30% of peak delivery. Weight their division averages by the square root of peak delivery. The initial aim is 34% of reach plus 26% of retained-power distance. A range advantage raises the aim, a disadvantage lowers it. A division with a useful window beyond enemy reach can maintain a one-sided salvo. Predicted torpedo reach sets a safety margin, capped so short-ranged guns can still engage. With no effective guns the division tries to clear enemy gun range.

The battle line uses this aim to turn from approach to broadside. Independent leaders compare twenty six-minute projections, including a turn penalty and the formation’s remaining distance error. Torpedo credit requires a loaded working tube, a feasible intercept inside range, firing arc and the normal opportunity threshold. The launch solver still enforces the actual firing conditions, including safe passage. No per-trial data is stored in a save.

## Light forces and cruiser patrols

[LightForceAvoidance.cs](../../Assets/NavalCombat/Core/NavalCombatCore/LightForceAvoidance.cs) runs after the ordinary station orders, roughly every 15 simulated seconds. BB and BC formations check the projected track of each hull against visible operational CA, CL, DD and TB contacts. The safety layer also covers independent automatic capital divisions. Manual helms, casualty departures and confirmed fleet withdrawal take priority. It does not read hidden waypoints, ammunition or enemy orders.

For each encounter, project relative motion to the closest point of approach over the next 300 seconds. Discard distant pairs that cannot reach the warning zone. A ship moving toward the formation increases the penalty. For each torpedo setting, take the lesser of 80% of catalogue range and 300 seconds of travel. Use the larger of the greatest reach plus 900 yards or 32% of a cruiser’s gun range, clamped to 1,500–6,500 yards, for the inner radius. The warning radius adds 270 seconds of observed travel, clamped to 1,800–5,000 yards. For cruisers it also covers 62% of gun range up to 12,000 yards. This allows for short-legged early torpedoes and retains a collision margin for unarmed contacts. Cruiser main bodies in cruiser-only battles screen against DD and TB threats while engaging the opposing cruisers.

When the nominal course is risky, score offsets in 15-degree steps up to 60 degrees either side. Penalties include the worst encounter, accumulated risk, remaining close at the end of the projection, exposing the bow or stern to the nearest capital ship, leaving station and changing course. The accumulated penalty is capped at the worst individual penalty to limit reactions to distant boat concentrations. An imminent inner-zone crossing within 120 seconds allows offsets up to 90 degrees and faster helm orders. Hull turning limits remain in force. Abreast or deploying divisions share the turn. In column each division can protect its own part of the line. The van continues to lay a wake. After 45 seconds clear the helm returns toward station by at most 12 degrees per check. The original follow chain stays in place. The model estimates launch opportunities from observed motion. It does not track torpedoes already in the water.

[CruiserPlanner.cs](../../Assets/NavalCombat/Core/NavalCombatCore/CruiserPlanner.cs) assigns missions on the ordinary two-minute planning clock. A cruiser squadron takes a nearby mobile BB or BC as support and keeps that ship until a replacement is over 3,000 yards closer or the support is unavailable. An offset station follows the projected track of the support. When the force starts without an eligible BB or BC, automatic CA divisions become the main body. Compatible divisions use the same line and wake rules as capital ships. With only light cruisers the strongest available automatic division anchors the other patrols. A single division keeps its own gun planner. Explicit patrol assignments, independent orders, manual helms and detached casualties are excluded from automatic core selection. A light cruiser leading only destroyers or torpedo boats remains a flotilla leader under `TorpedoBoatPlanner`.

The nearest non-automatic `cruiserMission` setting up the ShipGroup hierarchy sets a standing assignment. For example, use `<cruiserMission>Scout</cruiserMission>` on a cruiser division. Omission selects `Automatic`. The setting controls manoeuvre only. The existing fire control solver selects gun targets.

The following offsets are nominal. The patrol radius scales with the support ship’s design gun range divided by 20,500 yards, clamped to 0.42–1.15.

| Mission | Behaviour |
| --- | --- |
| Automatic | Spread stations on both flanks. Prefer close gun support for CA. Rotate CL divisions among scouting, screening and interception duties. |
| Scout | Take a forward station about 8,200 yards out on the contact bearing or the support's course when no enemy main body is visible. |
| Screen | Guard an offset station about 4,500 yards out. Temporary fleet disengagement recalls patrols to this duty. |
| CounterScreen | Engage approaching enemy cruisers from the friendly side of their track. Patrol at 6,000 yards when there is no assignment. |
| Intercept | Interpose against an approaching DD or TB, aiming about 3,000 yards short of its predicted position. Resume screening when clear. |
| Support | Cover the line with gunfire from an offset of about 3,200 yards. |
| Independent | Retain ordinary operational routing and tactical scoring. |

Only one patrol at a time claims each light contact. Specific scenario assignments get first choice. Far from the enemy a patrol navigates to its moving station. Within 16,000 yards the low-level planner combines station error, projected clearance from hostile capital ships, the mission target’s range and the division’s normalized firepower score. All trials start at the measured fix, projecting the lead once per trial. The saved patrol and temporary avoidance orders belong to the division head.

## Reproducing the range checks

Run these Editor scripts from the project root in Edit Mode after compilation. Use the same benchmark file on the comparison revision. Arguments are output folder name, duration in seconds, seed, fog setting and number of scenarios. The order is Yalu, Ulsan, Yellow Sea, Tsushima and Jutland. To repeat a single battle use the RunOne entry point with the zero-based scenario index as the final argument. Files go to the ignored `AgentPreview/Engagement/<label>` folder.

```powershell
unity command --project-path "$PWD" --timeout 220 script run -- --file Tools/NavalCombat/EngagementChecks.cs --entry EngagementChecks.Run --timeout 210
unity command --project-path "$PWD" --timeout 220 script run -- --file Tools/NavalCombat/JutlandFleetChecks.cs --entry JutlandFleetChecks.Run --timeout 210
unity command --project-path "$PWD" --timeout 900 script run -- --file Tools/NavalCombat/EngagementBenchmark.cs --entry EngagementBenchmark.Run --args '["After",3600,1916,true,5]' --timeout 870
```

The two-minute CSV samples give the nearest operational enemy BB, BC, CA or CL to each surviving formation leader, using actual positions for measurement. The helm sees only side contacts. The summary counts conventional gun records from those four shooter types, excluding rapid-fire batteries. Distance is measured at firing time, weighted by shots. “Vs line” counts records targeting those same four types, regardless of actual formation. Heavy batteries have at least 11.9 inches of calibre.

### Five-scenario comparison

Unity 6000.7.1f1, Windows, observer mode, fog on, seed 1916, 3,600 one-second steps. Old means revision `59dfae29`. The two runs for each scenario used identical start conditions. Both sides made new decisions. These results measure one engagement per version, including all subsequent changes in firing, damage and withdrawal. They cannot establish a universal performance delta or historical accuracy.

| Scenario | Side | Old median (yd) | New median (yd) | Old shots | New shots | Old vs line | New vs line |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Yalu River (1894) | Combined Fleet | 9479 | 5601 | 868 | 3809 | 868 | 3809 |
| Yalu River (1894) | Beiyang Fleet | 6484 | 5383 | 86 | 868 | 10 | 781 |
| Ulsan (1904) | Vladivostok Squadron | 8137 | 6680 | 1607 | 1451 | 1607 | 1451 |
| Ulsan (1904) | 2nd Fleet | 7796 | 6080 | 1223 | 883 | 1223 | 883 |
| Yellow Sea (1904) | Combined Fleet | 7268 | 6120 | 3471 | 3872 | 1687 | 2425 |
| Yellow Sea (1904) | 1st Pacific Fleet | 7679 | 7616 | 4564 | 4238 | 1322 | 2697 |
| Tsushima (1905) | Combined Fleet | 7907 | 6755 | 8425 | 10242 | 3896 | 6764 |
| Tsushima (1905) | Pacific Fleet | 10082 | 7173 | 3610 | 6181 | 2946 | 5518 |
| Jutland (1916) | Grand Fleet | 12599 | 10828 | 7111 | 8067 | 6806 | 5340 |
| Jutland (1916) | High Seas Fleet | 12992 | 11446 | 7993 | 8971 | 7216 | 8014 |

The timer covers only the model step. Loading, sampling, rendering and audio are outside the timer. Planning values are means for the full steps containing an assignment tick. Tsushima starts 60 seconds into a 120-second cycle. Its original periodic samples missed the tick, so the planning columns omit it. The benchmark now reads the simulation clock. A separate revised Tsushima run measured 70.75 ms per planning step and 42.09 s total, with identical shot counts and identical formation CSV data. The table retains the original paired total and p95.

| Scenario | Old total (s) | New total (s) | Change | Old p95 (ms) | New p95 (ms) | Old planning (ms) | New planning (ms) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Yalu River (1894) | 8.62 | 10.97 | +27.3% | 4.94 | 7.06 | 36.19 | 19.08 |
| Ulsan (1904) | 6.31 | 6.59 | +4.4% | 4.42 | 4.51 | 14.59 | 9.98 |
| Yellow Sea (1904) | 26.73 | 25.96 | -2.9% | 19.70 | 19.20 | 67.77 | 40.96 |
| Tsushima (1905) | 39.58 | 44.65 | +12.8% | 31.85 | 35.65 | — | — |
| Jutland (1916) | 111.58 | 116.15 | +4.1% | 86.74 | 81.24 | 170.66 | 161.45 |

At Yalu, the Beiyang heavy mounts fired 77 of 77 rounds at enemy battleships or cruisers, up from 0 of 31. The fleet withdrew after 49 minutes 59 seconds in the revised run. At Ulsan, Idzumo led the armored division with Naniwa scouting and Takachiho and Tsushima screening at the first decision. The Russian division kept its own formation. The more distant patrols spent much of the hour approaching. At Tsushima no sampled battleship leader before withdrawal was within 3,000 yards of an enemy gunship. This samples leaders every two minutes and does not exclude closer passes between samples.

All 19 engagement checks and all 51 existing fleet checks passed in the Editor. Against Yoshino the undamaged Dingyuan probe selected 2,880 yards with a 7,904-yard envelope. For Yoshino against Dingyuan the values were 6,271 and 12,282 yards. These are one-ship planning probes without fog. They differ from achieved firing distances with moving fleets.

## Reproduction in the Unity Editor

From this project root, with the Editor in Edit Mode and compilation complete, run the following PowerShell commands. The tools run in memory against the project assemblies. The first command exercises directed cases including succession, stragglers, manual control, fog, serialization, withdrawal and barbette hits. The remaining commands run the unmodified scenario with the chosen duration in seconds, random seed and fog setting.

```powershell
unity command --project-path "$PWD" --timeout 180 script run -- --file Tools/NavalCombat/JutlandFleetChecks.cs --entry JutlandFleetChecks.Run --timeout 150
unity command --project-path "$PWD" --timeout 900 script run -- --file Tools/NavalCombat/JutlandBenchmark.cs --entry JutlandBenchmark.Run --args '[4940,1916,false]' --timeout 870
unity command --project-path "$PWD" --timeout 600 script run -- --file Tools/NavalCombat/JutlandBenchmark.cs --entry JutlandBenchmark.Run --args '[1800,1916,false]' --timeout 580
unity command --project-path "$PWD" --timeout 600 script run -- --file Tools/NavalCombat/JutlandBenchmark.cs --entry JutlandBenchmark.Run --args '[1800,1916,true]' --timeout 580
```

The benchmark loads *The Battle Fleets Engage*, starts both sides in observer mode and times only `NavalGameState.Step(1)`. Loading, CSV sampling, presentation, audio and rendering are excluded. Track and order samples are recorded each simulated minute in `AgentPreview/JutlandFleet/Assessment/`. Losses in the order file reflect the last assessment and freeze when withdrawal becomes final. The heading spread uses the original six British and seven German main-body leaders for consistent comparison. After a casualty, a former leader may be on a separate withdrawal course. Use track positions and the event log to interpret the spread. Planning samples are every 120th second. Timing varies with machine load and events during battle.

## Verifying light-force encounters

The following commands use the same driver as the withdrawal checks. Use PowerShell 7 and the Unity Editor in Edit Mode. The last argument selects the output subdirectory under `AgentPreview/JutlandFleet`. A name ending in `Crossing` also sets up the closing-screen exercise in memory. The source scenario stays unchanged.

```powershell
function Measure-JutlandEncounter([int]$seconds, [bool]$fog, [string]$variant) {
    $parameters = ConvertTo-Json -Compress -InputObject @($seconds,1916,$fog,$variant)
    unity command --project-path "$PWD" --timeout 900 script run -- --file Tools/NavalCombat/JutlandBenchmark.cs --entry JutlandBenchmark.Measure --args $parameters --timeout 870
}
Measure-JutlandEncounter 4940 $true FinalFog
Measure-JutlandEncounter 4940 $false Final
Measure-JutlandEncounter 420 $false FinalCrossing
Measure-JutlandEncounter 420 $false HeldCrossing
Measure-JutlandEncounter 420 $false DrillCrossing
```

The baseline used the same harness on revision `49ef6f9d`. The Editor ran all 244 ships from 18:00 to 19:22:20 in observer mode with seed 1916. Each 15-second sample counts each operational battleship at most once per enemy category, regardless of how many ships are nearby. A single ship remaining close for a minute contributes four observations. Counts include detached ships and use ground truth for measurement even with fog enabled. The controller sees only current contacts. The ranges file records exposure and main-body contact. The duties file records station and avoidance orders by leader. Sampling runs outside the step timer.

### Controlled encounter

Three light cruisers approach King George V at 23 knots from 8,500 yards, on bearings offset by −6, 0 and +6 degrees from the van's course. A seven-minute exercise with automatic fire disabled compares six British divisions holding 135 degrees at 19 knots (`HeldCrossing`) with the same divisions on automatic helm (`DrillCrossing`). The minimum sampled separation rose from 408 to 1,682 yards. British battleship observations within 5,000 yards fell from 215 to 149. All 244 ships remained on the map. The six British heads held a common course at both four and seven minutes. The manoeuvre reduced exposure but could not prevent a fast opponent from closing.

With automatic fire enabled, observations within 5,000 yards fell from 216 on the baseline to 48. The minimum sampled separation rose from 887 to 3,212 yards. Damage and loss of operational contacts affect this comparison. Both runs counted 112 observations of a battleship within 16,000 yards of a hostile capital ship.

### Full engagements

Unity 6000.7.1f1 on Windows. Each cell below counts battleship observations within the given range. Main-body contact uses hostile BB and BC. Counts indicate exposure, not hits or unique encounters.

| Run | BB samples | CA/CL under 5,000 yd | DD/TB under 6,000 yd | Main body under 16,000 yd |
| --- | ---: | ---: | ---: | ---: |
| Fog on, baseline | 15,228 | 246 | 38 | 6,398 |
| Fog on, revised | 16,028 | 0 | 0 | 4,229 |
| Fog off, baseline | 16,115 | 0 | 67 | 2,589 |
| Fog off, revised | 16,269 | 0 | 0 | 3,223 |

The closest sampled cruiser and boat were 6,426 and 12,005 yards away with fog on, and 6,198 and 6,398 yards with fog off. Both revised runs produced all five coordinated patrol roles, emergency turns and recovery. The High Seas Fleet withdrew at 18:53:59 with fog on and 18:33:59 with fog off. The Grand Fleet retained a battle line in both cases. Fewer battleships spent time in range of the main body with fog on. Fifteen-second sampling can miss brief crossings. Results from one seed cannot establish a general safety or performance guarantee.

| Run | Total step time | Mean step | 95th percentile | Slowest step | Mean planning step | Simulation speed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Fog on, baseline | 132.21 s | 26.76 ms | 46.25 ms | 492.83 ms | 182.39 ms | 37.4× |
| Fog on, revised | 142.74 s | 28.89 ms | 75.59 ms | 214.69 ms | 152.96 ms | 34.6× |
| Fog off, baseline | 94.47 s | 19.12 ms | 34.51 ms | 384.62 ms | 173.38 ms | 52.3× |
| Fog off, revised | 152.00 s | 30.77 ms | 79.93 ms | 483.77 ms | 285.25 ms | 32.5× |

The revised runs took 8% and 61% longer respectively. The battles diverged after the first orders, changing engagement time and surviving ship counts. With fog off, for example, the original German withdrawal was at 18:17:59. To check the two new decision routines separately, an Editor probe repeated each 200 times for both sides at the initial fog-off positions after five warm-ups, restoring helms between trials. GuardDivisions averaged 1.05 ms per station check and PlanCruisers 1.37 ms per planning cycle. This probe excludes the downstream tactical scoring, routes, combat and presentation.

All 51 directed checks passed. In a separate Play Mode run, the scene loaded 244 ships and assigned 15 patrols. After warm-up, 60 simulated seconds at 5× took 11.99 seconds across 391 frames. The console reported zero errors and 96 automatic ID creation warnings.

## Earlier withdrawal checks

Unity 6000.7.1f1 passed all 32 directed checks. The damage checks cover a penetrating numeric hit, a non-penetrating HE hit under the legacy ID and an additional damage roll. The fleet checks include a nearer enemy on the opposite flank, friendly motion, interrupted contact, the six-minute delay, a saved temporary order, a return to pursuit and emergency withdrawal.

In the 244-ship run from 18:00 to 19:22:20 with seed 1916 and fog off, the High Seas Fleet opened the range at 18:19:59 and resumed battle manoeuvres at 18:23:59. At 18:41:59 it opened the range again and at 18:47:59 ordered withdrawal with an assessed 40.88% loss. The Grand Fleet confirmed enemy separation by 19:00 and retained its battle line through 19:22:20 despite a 32.70% loss. At that time Kaiser was steering 168 degrees and King George V was following at 171 degrees, about 8.5 nautical miles away. This is a fresh seeded engagement. A separate pre-revision scenario snapshot loaded with its existing orders intact.

| Simulation | Total step time | Mean step | 95th percentile | Slowest step | Mean planning step | Simulation speed |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 82 min 20 s, fog off | 145.60 s | 29.47 ms | 70.54 ms | 544.09 ms | 277.76 ms | 33.9× |
| 30 min, fog on | 58.77 s | 32.65 ms | 77.39 ms | 350.93 ms | 214.71 ms | 30.6× |

Both fleets retained their lines through 18:30 with fog on. The two runs differ in duration and combat events, so their timings cannot isolate the cost of fog. Planning steps still produce spikes. In a separate Play Mode check the naval scene advanced all 244 ships from 18:00 to 18:05. Applying a penetrating `102` to Benbow reduced its operational primary mounts from five to four. The Editor reported zero errors and 103 warnings, all for automatic ID creation.

## Earlier verification before the withdrawal revision

Unity 6000.7.1f1, Windows, 244 ships, observer mode, seed 1916. The baseline used revision `734ab324` before the fleet orders and collision prefilter. The final version passed all 19 directed checks. The original scenario files are unchanged.

| Step timing | Original, fog off | Fleet AI, fog off | Fleet AI, fog on |
| --- | ---: | ---: | ---: |
| Simulated minutes | 30 | 30 | 10 |
| Total time | 131.33 s | 55.12 s | 14.87 s |
| Mean step | 72.96 ms | 30.62 ms | 24.78 ms |
| 95th percentile | 129.76 ms | 68.21 ms | 60.52 ms |
| Slowest step | 1,478.49 ms | 522.73 ms | 236.25 ms |
| Mean planning step | 882.14 ms | 364.45 ms | 153.04 ms |
| Simulation speed | 13.7× | 32.7× | 40.4× |

The two 30-minute runs follow different engagements after the first orders. The timings include the entire model and the conservative latitude rejection for movement probes. They measure this workload and do not isolate the AI cost or guarantee a rendering frame rate. Planning still produces noticeable spikes.

At 18:10 the six original British leaders had a maximum pairwise heading difference of 0° compared with 31° in the original run. The German seven went from 132° to 21°. The British deployment order was logged at 18:08:14. By 18:18 the five inter-division gaps ranged from about 518 to 822 yards. The smallest sampled British inter-division distance over 30 minutes was about 507 yards. At 18:30 the British van was turning east and south while the rear still followed the earlier northeast track. The five gaps ranged from about 715 to 943 yards.

König left the formation at 18:12:29. Grosser Kurfürst issued the fleet withdrawal at 18:19:59. At 18:30 the German divisions were still completing the southward turn. The run ended before full disengagement. In the fog-on run, local contacts prompted immediate British deployment. A separate check moved every opposing ship beyond visibility and confirmed that the fleet stayed in cruising formation.

The naval scene also ran in Play Mode. It loaded all 244 ships and advanced four simulated minutes without a console error. The first two minutes advanced in two frames immediately after load, so they are unsuitable for measuring steady-state performance. With the scene warm, one simulated minute at 5× took 12.03 seconds over 406 frames, and another at 20× took 3.34 seconds over 53 frames. These are short Editor observations. Scene loading and the two-minute planning cycle can still cause visible stalls.

One Play Mode warning in this earlier run concerned the skipped `102` lookup, now covered in the directed checks. The other 97 warnings reported automatic ID creation.
