# Player command interface

P1 is an in-process, main-thread interface on the current `BattleSession`. Pass a player controller an `IBattleCommands` reference after participation starts. The game still owns the clock, simulation and UI. A host should serialize the returned values if an agent runs elsewhere. Do not give an untrusted caller the session, Editor script access or simulation objects. This interface is a view for a trusted client, not process isolation.

## Runtime agent connections (P3)

See [Runtime fleet agents](RuntimeFleetAgents.md) for the local controller, Chat Completions setup, JSON contract, timeout behavior and examples. Each agent seat can use its own connection. The game sends observations and applies validated decisions on that seat's behalf.

## Fleet seats and WEGO (P2)

Set **Fog-of-War** beside **Settings** on the scenario selection screen. It defaults to on and applies to both real-time and turn-based battles. In the briefing, select **Turn-Based Battle** and assign each fleet to a human, the built-in AI, or an agent.

- **Human** uses the existing map and orders. Open **Fleet** to review reports, issue formation orders or take over a pending agent. Choose **End turn · 2 min** to lock the fleet's orders. Pass control behind the opaque handoff screen if another human is planning.
- **Built-in AI** uses automatic maneuver and weapons. It never holds up the clock. A battle with only built-in controllers uses the existing observer mode.
- **Agent** defaults to the in-process command port. Choosing HTTP controller or Chat Completions enables automatic requests. A human takeover preserves the current orders and track history and revokes the old port.

All non-AI sides submit at the same simulation time. Commands edit their own fleet during planning. The clock stays paused until every such side has committed. The last commit starts one shared 120-second slice. A pause or speed change during execution preserves the remaining time. An end decision or scenario limit may shorten it. Each side gets an independent report, filtered at event time. Seats and contact histories live for this battle session only.

### Host setup and client loop

The Unity host can call `NavalGame.StartFleetTurns(seats, fog: true)` from a standalone briefing. In an application test, set fog on the loaded game state and call `BattleSession.StartFleetBattle(seats)` directly. Supply exactly one entry per root. For example, the following assigns the first fleet to an agent and the others to the built-in AI.

```csharp
var seats = session.RootGroups.Select((root, i) => new FleetSeat(root.objectId,
    i == 0 ? FleetController.Agent : FleetController.BuiltInAI)).ToArray();
game.StartFleetTurns(seats, fog: true);
IBattleCommands agent = session.GetAgentCommands(seats[0].SideId);
```

If the UI already started the battle, use `session.FleetSeats` to identify pending agents and skip setup. Give each controller only its assigned port. Use `session.HumanCommands` for a current human turn. Poll from the main thread, once per planning opportunity. Yield to Unity while waiting. A simulated time stamp alone cannot distinguish a pending seat from an already committed one.

```csharp
var view = agent.GetSituation();
if (view.OrdersOpen)
{
    var last = agent.GetTurnEvents();
    var lost = agent.GetContactMemory();
    var review = agent.GetCommandReview();
    // Replace the empty batch with decisions based on the seat's data.
    BattleOrder[] orders = Array.Empty<BattleOrder>();
    if (agent.ValidateOrders(view.Time, orders).All(x => x.Valid) &&
        agent.SubmitOrders(view.Time, orders).All(x => x.Applied))
        agent.EndTurn(view.Time);
}
```

`Ready` means committed. `Resolving` includes a pause during execution. `OrdersOpen` is authoritative for that port. A revoked port or stale timestamp raises an exception. Stop using handles when a battle is replaced. The shared UI assumes trusted local participants.

### Memory, formation and feedback

- `GetContactMemory()` returns only lost contacts. It records position, heading, speed, observed damage and time while visible. A geodesic projection assumes constant course and speed. Age is in simulation seconds. Hidden course changes and damage cannot update it. A sighting supersedes the estimate. Lost tracks are never weapon targets.
- `GetCommandReview()` returns ships whose range from the reference exceeds the ordered distance by more than the larger of 250 yards or 50 percent. It also lists currently concentrated batteries, their shooters and the game rule's penalty. This is a snapshot of assignments, not evidence of fire. Use the turn report for resolved shots.
- Call `ValidateFormation` before `SubmitFormation` with the same timestamp and order. Both return the proposed sailing sequence and detachments. The operation covers whole command trees, so validation checks every affected ship. Screening groups must first be released from screen duty.
- `DeployLine` takes independent division leaders in sailing order, including each leader's existing followers. `Detach` takes individual ships belonging to the same formation. It reconnects the remaining ships and gives a replacement leader the previous leader's course and speed within its limits. Detached ships hold their actual course and speed until ordered elsewhere.
- `Regroup` takes a member of a formation. It automatically detaches ships below the optional maximum-speed threshold or at or above the damage threshold. It reforms the remaining ships in one operation. This is a one-time command. Reassess each turn if the thresholds should continue to apply. The order is rejected if no leader would remain.

```csharp
var line = new FormationOrder(FormationAction.DeployLine, divisionLeaderIds, SpacingYards: 550);
var proposal = agent.ValidateFormation(view.Time, line);
if (proposal.Valid) agent.SubmitFormation(view.Time, line);
// At a later planning window, using a fresh view and the current leader
var regroup = new FormationOrder(FormationAction.Regroup, new[] { currentLeaderId },
    SpacingYards: 550, MinimumKnots: 15, DamageLimitPercent: 50);
```

## Single-player decision cycle (P1)

```csharp
IBattleCommands player = session;
var view = player.GetSituation();
var stations = player.GetFormation();
var ship = view.Friendly.First(x => x.UnderCommand && x.Leader && x.State == "Operational");
var detail = player.GetShipDetail(ship.Track.Id);
var guns = player.GetFireControl(ship.Track.Id);
BattleOrder[] orders = {
    new(BattleOrderKind.Course, ship.Track.Id, Heading: 120, Knots: Math.Min(16, ship.MaxKnots))
};
if (player.ValidateOrders(view.Time, orders).All(x => x.Valid) &&
    player.SubmitOrders(view.Time, orders).All(x => x.Applied))
    player.EndTurn(view.Time);
```

Yield to the game loop. Once paused or ended, read `GetTurnEvents()` and a fresh situation. The game runs up to 120 simulation seconds at its existing speed. A human pause, end decision or time limit can shorten the slice. The report is null until the slice finishes and is cleared on the next requested turn or battle reset. The host handles end decisions and faults. Avoid simultaneous UI edits. Time rejects stale turns but cannot detect another edit at the same pause.

## Information boundaries

- Friendly tracks include allies. Only ships with `UnderCommand` can receive orders. Ship details and fire control accept friendly IDs only. Formation rows show actual and ordered distances in yards. Bearings use the reference ship's bow unless marked absolute.
- Under fog, contacts follow side visibility and the HUD's damage bands. A contact leaving the snapshot does not establish a sinking. Local sightings govern target selection. Gun solutions describe current assignments, including arc, blocking, concentration and probability. They do not predict other targets.
- Gunfire and launch totals use the session's visible event stream. Incoming shots by unseen ships can be missing. Friendly damage and torpedo hits are independent of attacker visibility. New and lost contacts compare the two endpoints. Do not infer continuous visibility between samples.

## Orders

Use the same timestamp for validation, submission and advancing. A validation error prevents the entire batch. Submission validates again and reports each applied edit. If the underlying session rejects an edit during application, earlier edits are retained and subsequent entries remain unapplied. Refresh before retrying.

- `Course` takes direct helm and detaches a follower. Headings are degrees clockwise from north. Speed is in knots. Use `Follow` with optional spacing, `Relative` with yards and bearing, or `Screen` for a suitable division. Detach an existing link before reversing it. Issue one movement order per ship per batch.
- `AttackConstraint` and `ClearConstraint` affect the next automatic assignment. `ManualBattery` assigns operational guns in arc and working directors of one zero-based battery immediately. It neither launches a salvo nor changes doctrine. For persistent manual targeting, explicitly set fire doctrine to Manual at the ship or an inherited command level first. The P1 `FireDoctrine` order edits only the named ship. Use Inherited to resume the parent's setting. Check concentration before massing fire.
- Inspect actual tracks, formation and gun solutions after the turn. Applied orders record acceptance, not successful maneuvers or hits.
