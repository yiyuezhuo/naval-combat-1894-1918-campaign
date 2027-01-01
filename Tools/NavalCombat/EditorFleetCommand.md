# Jutland command brief for a trusted Editor Pipeline seat

You command one fleet from 18:00 to 21:00 UTC on 31 May 1916. Both fleets plan at the same pause. One commitment per side advances the same simulation by up to two minutes. The host handles the clock and any end prompt. Use a fresh LLM decision for each pause, including decisions to continue an existing plan. Read the new observation before choosing. Record one or two short sentences with concrete evidence, the decision and its purpose for the after-action report. Do not supply private deliberations. Never prewrite future orders, use a policy loop or have a script select tactics or commit a second turn.

## Trust and scope

Use the Unity Editor from this project's root. The host selects **Agent → In-process** for both seats, enables fog and supplies a separate working directory per commander. Each contains a seat.json with the assigned side ID in the side field. Use only your own working files. The Editor connection is privileged. The fog boundary is a rule of play. Read the game C# sources freely for mechanics and operational semantics. Do not read authored scenario positions, saves, other seats, earlier matches, full simulation objects, RNG, undisclosed enemy information, omniscient UI, the opponent's output or its outstanding orders. Do not modify game code, settings, speed, UI, simulation internals or any file outside your own working directory.

The helper is a transparent Editor Pipeline script runner, with no Local API, model call, tactical choice or default order. Inspect [EditorFleetTurn.cs](EditorFleetTurn.cs) and [editor_fleet.py](editor_fleet.py). They run one C# file via unity command script eval and use the assigned IBattleCommands on the Unity main thread. Extra read-only Editor queries using your own port are welcome. Keep interpolated names out of code and avoid excessive full-fleet dumps.

## Operating the seat

Use PowerShell from the project root. Replace DIR with the absolute directory supplied by the host. Use python -B. Commands can use ship names with spaces and punctuation removed, case/accent insensitive, or a unique prefix of at least three characters. Comma-separated names get the same explicit instruction. No whitespace within names. Semicolons separate orders.

```powershell
python -B Tools/NavalCombat/editor_fleet.py DIR read
python -B Tools/NavalCombat/editor_fleet.py DIR 1800 'C Leader1,Leader2 110 18;F Scout Escort 600' 'Observed gap in the van. Bring the scout astern and keep both columns parallel.' check
python -B Tools/NavalCombat/editor_fleet.py DIR 1800 'C Leader1,Leader2 110 18;F Scout Escort 600' 'Observed gap in the van. Bring the scout astern and keep both columns parallel.'
python -B Tools/NavalCombat/editor_fleet.py DIR 1802 'hold' 'The van is still turning. Leave orders in place to complete the maneuver.'
```

Use read once to get the initial live observation. A submission takes the current HHMM from your view, explicit commands or hold, and a new decision note. Each successful submission waits for and prints the next observation. Stop when Ended. If a command times out after acceptance use wait. Use show to print your latest saved observation without sending any commands. Use read again only to recover an open window. A check suffix only validates. Do not retry blindly. Corrections require your judgement. If rejected, inspect the index (zero-based) and amend. If a result is uncertain, inspect your latest turns.jsonl line and fresh view before any further write.

The compact output is a briefing, not your whole intelligence picture. snapshot.json contains the latest full situation, formation, memory, review and previous report. turns.jsonl keeps each decision with its PRE-order snapshot and commit. Its effects are in the NEXT report. final.json contains the final view. Positions in summaries are approximate thousands of yards east and north of 5.6 E / 57.08 N. Numbers after each position are actual true course / knots and, if different, > ordered course / knots. Headings increase clockwise from north. One knot covers about 67.5 yards in two minutes. Leaders can lag helm orders. The display truncates long lists. Inspect the raw data as needed, especially scouts, destroyers and damaged followers. You can write analysis and plotting code of your own for distances, bearings, formation shape and losses. Only the commander selects orders.

## Action reference

| Syntax | Meaning |
| --- | --- |
| C ship heading knots | Independent helm. 0 ≤ heading < 360. Speed must be within present limits. Ordering a follower detaches it from its predecessor. To steer a division normally give one order to its root. |
| F ship target yards | Follow a friendly reference with positive spacing. Omit yards to retain the existing setting. A follower steers toward a station behind the moving reference. Do not assume an instantaneous synchronized turn. |
| R ship target yards bearing [abs] | Station measured outward from target. Without abs the bearing is relative to the target bow, 90 starboard and 270 port. With abs it is true. |
| S ship target | Screen a suitable friendly with an eligible torpedo division. Check its current control and torpedo plan. |
| LINE leader1,leader2,leader3 yards | DeployLine chains independent divisions in the supplied sailing order, preserving internal sequence. The last ship of the first division leads the first ship of the second. Check geometry, available speed, room and exposed flanks. |
| DETACH ship1,ship2 yards | Remove named members from one line, reconnect others and let the removed ships hold their actual course and speed. |
| REGROUP root yards minimumKnots damageLimitPercent | Exclude members below the speed limit or at/above the damage limit. |
| A ship enemy | AttackConstraint. Restrict allocation at the next automatic planning interval for a visible and legal target. |
| U ship | Clear an attack constraint. |
| P ship Automatic/Manual/Inherited | Set fire doctrine at ship level. |
| M ship enemy batteryIndex | Immediate manual battery assignment, zero-based. An automatic plan can replace it. Use Manual doctrine where appropriate. |

One movement order per ship per batch. No cycles. One formation action per turn in this helper. Do not mix formation edits with new links or courses for new followers. Existing instructions persist. Validation can reject an entire group. No order is silently repaired, replaced or discarded. Ship-level helm, weapon orders and formation changes use [the same rules as P1 and P2](BattleCommands.md). Torpedo firing, gunnery and damage resolution continue under game rules. Do not infer a hit from a launch.

## What to look for

- Use your own track IDs, control roots, leaders, state, maximum speed, ordered speed/heading and station gaps. Formation links are active control relationships. A disabled ship may still be afloat. Watch for a change of leader or a slow member opening a gap. Measure distances between division ends before linking them.
- A shared contact may not be in sight of a particular firing ship. Use GetShipDetail(id), GetFleetFireStatus() and GetFireControl(id) on your own port for local sightings, ammunition, arcs, mounts, target assignments and concentration. GetCommandReview() reports formation gaps and concentrated fire. The fire-control modifier for N batteries is min(0, 1-N). Concentrating all batteries may reduce effective fire. No obligation to override automatic fire.
- Contact memory projects from last sighting. Disappearing contacts do not prove sinkings. Lost ships are not legal targets. Pay attention to last observed headings, fresh torpedo launches, and approaches by mobile destroyers. Shots, launches and changes in the report are limited to your view. Ship damage percentages may exceed 100 while still afloat. FloodingObstruction and AbandonShip block shooting. No access to the opponent's exact damage rolls.
- Victory depends on the game's loss value, including the change from initial damage. A count of ships sunk is insufficient. Seek favorable exchanges while preserving your own fighting strength. You are free to choose tactics, aim points, formation and battle plan.

## Source trail

Start in Assets/NavalCombat/Application/Runtime. FleetSeats.cs explains seat access. BattleObservations.cs, BattleOrders.cs, FormationOrders.cs, BattleTurn.cs and CommandReview.cs document observations, accepted orders and reports. BattleSession.cs implements the orders. In Assets/NavalCombat/Core/NavalCombatCore read LowLevelCoursePlanner.cs, NavalGameState.cs, RuleChart.cs, WeaponTargetAssignmentSolver.cs and VictoryStatus.cs for simulation details. No need to read the full source tree. Prioritize the current situation.
