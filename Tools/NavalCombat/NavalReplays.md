# Naval replays

Choose **Watch replay** in the after action report or **Save replay** in the report or battle menu. A mid-battle export covers the history through the instant of export. A resumed battle keeps the history present in its saved state. No recording switch is needed.

Open **Replays** in the scenario archive to browse files under **NavalReplays** in Unity's persistent data directory. The library lists the current NCR3 format only. Older recordings remain on disk. Files contain both sides, including hidden ships and their logs. Share them with opponents only when revealing the battle is appropriate.

## Controls

- Press Space to play or pause. Select a rate from 1× to 480×, drag the time slider, use the two-minute buttons or press the arrow keys for one-second jumps.
- Switch between all fleets and individual fleet views. Fleet views use the historical fog setting and fleet contact changes. Counts cover visible rounds, hits and launches during the last ten simulation seconds.
- Switch between 2D and 3D. Select a ship to inspect it. Drag to pan, right-drag to orbit in 3D, and scroll to zoom. Follow centres the camera on the selected ship. Escape returns to the report or archive.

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

With the Unity Editor compiled, run `dotnet test Tools/NavalCombat/Tests/NavalCombat.Tests.csproj --filter FullyQualifiedName~NavalReplayTests`. The fixtures cover round trips, independent fleet turns, original-world restoration, contact loss, silent seeks, synchronized gunfire, torpedoes, damage and partial-minute endings.
