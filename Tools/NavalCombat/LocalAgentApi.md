# Local fleet API

The game hosts one IPv4 loopback listener per battle. Each controller pulls its own fog-filtered observations, plans while the simulation is paused and commits one fleet. Other seats can use a human, the built-in AI, an in-process client or an outgoing [runtime agent](RuntimeFleetAgents.md).

## Two local controllers

1. Check **Fog-of-War** beside **Settings** on the scenario selection screen, then open a standalone scenario. Select **Turn-Based Battle**, choose **Agent → Local API** separately for both sides and start.
2. Open **Fleet**. Use **Copy private connection** for one fleet. Save that single JSON object to a private file outside the project. Repeat for the other fleet using a separate file. Close the dialog so orders can resume.
3. Give each session only its own file. Ask it to control that seat through `local_agent.py`, wait for turns and use no other game data. With two concurrent sessions either can go first. When using a single operator to alternate sessions, switch after each commit. Waiting for the next turn before switching will block both.
4. At each new timestamp inspect the last report and plan again. Simulation advances by up to 120 seconds once all active seats have committed. A pending disengagement or similar end decision belongs to the host. Leave the result screen open until both clients have read their final reports.

The host UI and the computer account are trusted. Separate sessions on the same account can access each other's files if allowed to do so. For a fair match, restrict access to the assigned connection, avoid shared logs during play and disable access to the Editor and scenario data. Tokens are bearer credentials. Keep them out of prompts, version control, logs and command lines. Clear clipboard history as appropriate. Use **Replace token** to revoke a leaked token. Switching away from Local API or taking over a seat revokes access. Returning to the archive or leaving the scene closes the listener. A restarted battle needs fresh connections.

## Client

Python 3.10+ works without external packages. Run from the project root, replacing the path with the private file for that session.

```powershell
python -B Tools/NavalCombat/local_agent.py "$env:TEMP\my-seat.json" situation
python -B Tools/NavalCombat/local_agent.py "$env:TEMP\my-seat.json" orders/validate --body .\orders.json
```

From Python, add `Tools/NavalCombat` to the import path. This example deliberately keeps existing orders for **one** turn.

```python
from local_agent import LocalAgent
client = LocalAgent(connection_path)
snapshot = client.snapshot()
view = snapshot["situation"]
if view["ordersOpen"]:
    client.play(snapshot, "Maintain the present course and fire doctrine.", log=private_log_path)
```

`snapshot()` long-polls until planning is open or the battle ends. `play(snapshot, intent, orders, formation, log)` validates and applies an optional formation, then validates and applies the order list against the new formation, then commits. These are separate requests. An earlier successful edit remains in place if a later request fails. Refresh the snapshot before correcting a plan. After a lost response check `time` and `ready` before retrying. No client write retries are automatic. The optional log is private JSON Lines with the pre-order snapshot, intent, commands, replies and commit. Save the final snapshot separately.

## Wire format

The private connection contains `baseUrl` of the form `http://127.0.0.1:<port>/api/v1/agent` and `token`. Append one of the paths below. Send `Authorization: Bearer <token>` on every request. No query parameters, proxies, browser origins or URL tokens. POST requires UTF-8 `application/json` with a content length of 1–65536 bytes. Use the exact ISO timestamp from `situation.time` as `at` and the seat's actual track IDs. Commands and enums are case sensitive. Records use camelCase and the [battle command](BattleCommands.md) rules.

| Method | Path | Result |
| --- | --- | --- |
| GET | `/situation` | Clock, phase, fog, weather, own ships, current contacts, ready and resolving flags |
| GET | `/wait-for-turn` | Situation when orders open or phase is Ended. HTTP 204 after 20 seconds means wait again |
| GET | `/snapshot` | One main-thread read of situation, formation, report, memory and review |
| GET | `/formation` | Command links, ordered and actual stations |
| GET | `/ships/{id}`, `/fire-control/{id}` | Own ship detail and individual mount solutions respectively |
| GET | `/weapons` | Fleet firing status and sightings |
| GET | `/contacts/memory` | Last observed contacts and estimates |
| GET | `/turn-events` | Most recent completed turn, null initially |
| GET | `/review` | Formation gaps and concentration penalties |
| POST | `/orders/validate`, `/orders` | Preview or apply up to 256 orders. Inspect each result's valid, applied and reason fields |
| POST | `/formation/validate`, `/formation` | Preview or apply one DeployLine, Detach or Regroup plan. Check line and detached IDs |
| POST | `/end-turn` | Commit this seat. Send only the timestamp |

Replace the illustrative clock and IDs before use. The three bodies below are for orders, formation and end-turn respectively.

```json
{"at":"1916-05-31T18:00:00Z","orders":[{"kind":"Course","shipId":"leader-id","heading":110,"knots":18}]}
```
```json
{"at":"1916-05-31T18:00:00Z","formation":{"action":"DeployLine","shipIds":["first-id","second-id"],"spacingYards":550}}
```
```json
{"at":"1916-05-31T18:00:00Z"}
```

Movement orders include Course (heading and knots), Follow (targetId and optional yards), Relative (targetId, yards, bearing and optional absolute) and Screen (targetId). Course makes a ship independent. To preserve a line, steer its leader. FireDoctrine takes doctrine Inherited, Automatic or Manual. AttackConstraint takes targetId and affects automatic allocation at the planning interval. ClearConstraint removes it. For immediate ManualBattery orders give targetId and zero-based battery, and disable automatic fire at the appropriate doctrine level to prevent reassignment. Check concentration before assigning multiple batteries.

A dialog, handoff or agent pause blocks submission. HTTP 409 indicates a closed or stale window or an unavailable object. HTTP 401 requires a fresh valid connection. HTTP 400 indicates a malformed command. HTTP 200 for validation or submission may still include invalid commands. Each controller must read its own results. The API exposes no seat selector, scenario file, unfiltered score, direct clock control or command to end the battle.

For a host integration use `game.ConnectLocalAgent(sideId)` on a configured Agent seat and pass `game.LocalAgentConnection(sideId)` privately to its controller. Connecting again rotates access. Network workers never enter the simulation. The main thread checks the grant and current seat on each dispatch and obtains observations only through `IBattleCommands`.
