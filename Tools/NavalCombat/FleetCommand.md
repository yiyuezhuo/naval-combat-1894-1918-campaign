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
- **Enemy movement.** Compare consecutive positions of the same visible ships from a fixed reference point for each interval. This removes the effect of friendly motion. At least 60% of local enemy tonnage must move away at a radial speed of at least five knots for two consecutive intervals. New, interrupted or stale contacts cannot contribute to that evidence. On confirmation the fleet cancels tentative withdrawal and battle lines steer a closer intercept beyond 12,500 yards.
- **Temporary disengagement.** Two consecutive assessments with depletion and local strength below 85% of the opponent's order a turn away. The line stays together and its van can turn up to 30 degrees per assessment. The fleet resumes normal manoeuvres if depletion clears, the balance returns to parity, local opponents disappear or enemy separation is confirmed.
- **General withdrawal.** If pressure persists for six minutes of temporary disengagement, the fleet withdraws. One fresh observation of separation delays commitment for confirmation. At 55% lost the fleet withdraws immediately on assessment, including when the enemy is retiring. Automatic divisions steer parallel withdrawal courses and the gunnery solver remains active. A confirmed withdrawal stays in force after contact is lost and when loading older saves.

The damage chart resolves numeric `102` from the warship tables and additional rolls. The legacy spelling `DE102` uses the same primary barbette handler.

## Reproduction in the Unity Editor

From this project root, with the Editor in Edit Mode and compilation complete, run the following PowerShell commands. The tools run in memory against the project assemblies. The first command exercises directed cases including succession, stragglers, manual control, fog, serialization, withdrawal and barbette hits. The remaining commands run the unmodified scenario with the chosen duration in seconds, random seed and fog setting.

```powershell
unity command --project-path "$PWD" --timeout 180 script run -- --file Tools/NavalCombat/JutlandFleetChecks.cs --entry JutlandFleetChecks.Run --timeout 150
unity command --project-path "$PWD" --timeout 900 script run -- --file Tools/NavalCombat/JutlandBenchmark.cs --entry JutlandBenchmark.Run --args '[4940,1916,false]' --timeout 870
unity command --project-path "$PWD" --timeout 600 script run -- --file Tools/NavalCombat/JutlandBenchmark.cs --entry JutlandBenchmark.Run --args '[1800,1916,false]' --timeout 580
unity command --project-path "$PWD" --timeout 600 script run -- --file Tools/NavalCombat/JutlandBenchmark.cs --entry JutlandBenchmark.Run --args '[1800,1916,true]' --timeout 580
```

The benchmark loads *The Battle Fleets Engage*, starts both sides in observer mode and times only `NavalGameState.Step(1)`. Loading, CSV sampling, presentation, audio and rendering are excluded. Track and order samples are recorded each simulated minute in `AgentPreview/JutlandFleet/Assessment/`. Losses in the order file reflect the last assessment and freeze when withdrawal becomes final. The heading spread uses the original six British and seven German main-body leaders for consistent comparison. After a casualty, a former leader may be on a separate withdrawal course. Use track positions and the event log to interpret the spread. Planning samples are every 120th second. Timing varies with machine load and events during battle.

## Verification of the withdrawal revision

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
