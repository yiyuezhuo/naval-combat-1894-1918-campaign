# Naval replays

Choose **Watch replay** in the after action report or **Save replay** in the report or battle menu. A mid-battle export covers the history through the instant of export. A resumed battle keeps the history present in its saved state. No recording switch is needed.

Open **Replays** in the scenario archive to browse files under **NavalReplays** in Unity's persistent data directory. The library lists the current NCR3 format only. Older recordings remain on disk. Files contain both sides, including hidden ships and their logs. Share them with opponents only when revealing the battle is appropriate.

## Controls

- Press Space to play or pause. Select a rate from 1× to 480×, drag the time slider, use the two-minute buttons or press the arrow keys for one-second jumps.
- Switch between all fleets and individual fleet views. Fleet views use the historical fog setting and fleet contact changes. Counts cover visible rounds, hits and launches during the last ten simulation seconds.
- Switch between 2D and 3D. Select a ship to inspect it. Drag to pan, right-drag to orbit in 3D, and scroll to zoom. Follow centres the camera on the selected ship. Escape returns to the report or archive.

## Battle log

Click **Battle log** beside the ten-second counts. The panel works in both chart and 3D views. Selecting a ship on the map with the panel open filters both incoming and outgoing events. Click the ship name in the header to return to all ships. **Only** focuses the log on an event's target, including a ship that has sunk.

- **Battle log** groups impacts by time, shooter, target and weapon type. Select a row to highlight the ships at their current positions and inspect individual hits. A line links the participants when both are visible. It is not a projectile trajectory. Condition changes are dated to the first track fix that shows them.
- **Major events** shows torpedo hits, explosions and sinkings. Amber marks above the slider select these events. Closely spaced marks share a button that selects the latest event in the cluster. The collapsed feed shows up to two major events from the last ten seconds.
- **Gunnery analysis** groups gun records by time, shooter, target, weapon type and calibre, including misses. It shows observed hits per round and mean range. This index is built on first use.
- **Ship reports** shows stored text in its original language. These reports can name unobserved ships and are suppressed for periods with fleet fog. The structured log checks visibility at the event time, masks unidentified attackers and withholds internal enemy damage details. Under fog, gunnery analysis covers own guns against visible targets.

Selecting an entry or scrolling through history holds the list in place while playback continues. **Latest** resumes automatic updates. **Replay from −5 s** starts five seconds before the selected event and pauses two seconds after it, bounded by the tape. The clip plays at 1× and restores the selected rate. A manual seek cancels the clip. Neither the log nor the markers show future events.

## Data and timing

The sole source is the naval game state at export. The NCR3 header contains a title, time range, clock offset and payload length. Its one payload is the GZip-compressed XML serialization of that state. Combat runs without a replay recorder, per-second replay snapshots or periodic compression. Serialization happens on request.

```csharp
var tape = NavalReplay.FromState(session.GameState, session.ScenarioTitle, session.TimeZoneOffset);
tape.Save(output);
```

```csharp
var tape = NavalReplay.Load(input);
using var player = new NavalReplayPlayer(tape, scenarioDataSource);
player.Seek(120);
```

Use a paused or completed session when exporting. The player installs a private deserialized model in the global entity registry. Dispose it before accessing the original combat session. Only one world can be active at a time. The presentation never steps the combat engine or issues orders.

- Ships retain the first fix, minute fixes and their terminal pose. Interpolation uses position, heading and speed. Stops, tight manoeuvres and multiple turns within a minute are approximate.
- Gun events use existing mount and rapid-fire records. Torpedoes use their launch and end times and positions. Seeking changes presentation state silently. Forward playback presents the events crossed by the clock.
- Direct hit damage is applied between fixes. Other damage, machinery flooding, fires and searchlights reflect the latest known fix. Recorded loss time, sinking progress and explosion events drive destruction effects. Final sea state and visibility settings supply the environment.
- Contact history stores fog changes and fleet acquisitions and losses. Enemy tracks use fixes within the current sighting. When the next fix falls behind fog the ship continues on its last observed course. A lost contact retains the last recorded visible fix. Trail reconstruction on seeks respects the current sighting.
- `BattleSession.GetBattleLogs()` filters by playback time and viewpoint. The underlying state includes the entire history and final equipment and order data. Use it for offline review only. Intermediate positions cannot serve as resumable saves.

## Verification

With the Unity Editor compiled, run `dotnet test Tools/NavalCombat/Tests/NavalCombat.Tests.csproj --filter FullyQualifiedName~NavalReplayTests`. The fixtures cover round trips, independent fleet turns, original-world restoration, contact loss, silent seeks, synchronized gunfire, torpedoes, damage, partial-minute endings, log grouping, historical visibility and timed event review.
