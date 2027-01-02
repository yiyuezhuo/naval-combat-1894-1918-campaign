# Runtime fleet agents

On the scenario selection screen, leave **Fog-of-War** enabled if controllers should only see shared contacts. Select a standalone scenario, open **Turn-Based Battle** and assign **Agent** to one or more fleets. Choose each fleet's connection independently. Existing single-player, observer and in-process options remain available.

| Connection | Behavior |
| --- | --- |
| In-process | Default. Wait for a client using [IBattleCommands](BattleCommands.md). No network calls. |
| HTTP controller | POST a seat observation to a custom service. The response is one decision. |
| Chat Completions | POST a system message with the rules and a user message with the observation. Read one decision from the first assistant message. |
| [Local API](LocalAgentApi.md) | The game listens on loopback. One local client per seat pulls observations and submits orders with a private token. |

For two independent Codex sessions, choose **Local API** twice and give each session only its own private connection. The following POST controller example covers the outgoing HTTP option.

## Local example

From the project root, run the included controller with Python 3.10 or newer. It uses the standard library and listens only on loopback.

```powershell
python Tools/NavalCombat/agent_controller.py
```

Choose **HTTP controller** and keep `http://127.0.0.1:8765/turn`. Leave the token blank. Choose Human for the other side if you want to inspect each turn. The sample uses a simple deterministic policy. It steers the first eligible independent capital ship or armored cruiser toward a contact and turns to bring its broadside to bear at shorter ranges. Without a suitable leader or sighting it holds existing orders. Stop the service with Ctrl+C.

## Model connection

Select **Chat Completions** and supply the full POST URL of a compatible service, for example `http://127.0.0.1:8080/v1/chat/completions` for a local server on that port. Enter the model's exact identifier. If the service needs authentication, enter the token without the Bearer prefix. Optionally describe a mission in **Objective**. The client uses non-streaming `model`, `messages` and `stream: false`. It reads `choices[0].message.content` as a JSON string. Providers that only support other protocols can be used behind a custom HTTP controller.

The game initiates outbound requests. It does not open a listening port. Use HTTPS for remote servers. Plain HTTP is limited to loopback. Redirects, cookies, URL credentials, query parameters and URL fragments are disabled. Tokens are supplied to the connection in memory and are not written to game settings, logs or scenarios. Choose trusted endpoints. Each request contains the fleet's view, its objective and last accepted intent. Fleets sharing one endpoint depend on that service to keep information separate.

Each connected seat starts one request for each open 120-second simulation interval. Retries and reconnects can add requests. A three-hour scenario has 90 nominal windows per seat. The first four Jutland requests to a local chat protocol fixture were about 36–39 KB each. Size varies with fleet size, contacts and events. Check the provider's context window and pricing before unattended play. No provider account or model is bundled.

## Decision contract

The observation is a JSON object with `protocol` equal to `naval.turn.v1`. Both connection types use the same observation and decision. Ship names and intent are data. Use IDs from the current seat's observation for orders.

- `requestId` identifies this particular request. Return it unchanged. The game checks seat ownership, time, fog mode and the command window again before applying a response.
- `fleet`, `time`, `endTime`, `turnSeconds`, `fog`, `visibility`, `seaState`, `objective` and `previousIntent` describe the command context. Simulation timestamps are UTC. Timeout uses elapsed real time.
- `friendly`, `contacts`, `lost`, `stragglers` and `concentration` are compact row arrays with comma-separated column names in the accompanying column fields. Battery rows use `batteryColumns`. A friendly ship has an F alias. An enemy has an E alias. They are stable within a connection. Reconnecting can assign new aliases. A last-turn event may have a null alias for a track no longer available.
- A ship's `sightings` field lists visible enemy aliases, for example `E1,E4-E7` means E1 and E4 through E7 inclusive. Shared contacts can guide maneuver. Local sight is required to target a ship. Lost positions are dead-reckoning estimates. Distances use yards, speed uses knots, and headings use degrees clockwise from north.
- `lastTurn`, when available, contains visible gunfire aggregated by shooter and target, visible torpedo launches, contacts gained and lost, and friendly damage changes. A lost contact does not confirm a sinking.

Respond with a single JSON object. No Markdown fences, code, tool calls or extra fields. Only `requestId` and `orders` are required. An empty array commits without changing standing orders. `intent` is optional and limited to 400 characters. Responses are limited to 256 KiB and 256 ship orders.

```json
{
  "requestId": "COPY_FROM_OBSERVATION",
  "intent": "Deploy the divisions toward the eastern flank.",
  "formation": {
    "action": "DeployLine",
    "shipIds": ["F1", "F5", "F9"],
    "spacingYards": 550
  },
  "orders": [
    {"kind": "Course", "shipId": "F1", "heading": 105, "knots": 18}
  ]
}
```

Each order needs `kind` and `shipId`. Field and enum names are case-sensitive.

| Kind | Additional fields |
| --- | --- |
| Course | `heading`, `knots` |
| Follow | `targetId`, optional `yards` |
| Relative | `targetId`, `yards`, `bearing`, optional boolean `absolute` |
| Screen | `targetId` |
| FireDoctrine | `doctrine` set to Inherited, Manual or Automatic |
| AttackConstraint | `targetId` for the next automatic assignment |
| ClearConstraint | None |
| ManualBattery | `targetId`, zero-based `battery`. Doctrine is unchanged. |

An optional single `formation` accepts `DeployLine`, `Detach` or `Regroup`, `shipIds` and optional `spacingYards` (default 500). Regroup takes one ship and optional `minimumKnots` and `damageLimitPercent`. Avoid follow, relative or screen links in a formation batch. Direct course orders may steer the resulting leader, detached ships and unrelated ships. Both parts are preflighted before mutation. In the event of an interruption during application, the game pauses for inspection because previously applied edits may remain.

## Recovery and lifecycle

The timeout is 1–600 real seconds and defaults to 60. **Wait for retry** leaves a failed seat uncommitted. In **Fleet**, choose **Retry**, **Keep orders this turn**, **Change connection** or **Take command**. **Keep orders and commit** automatically retains existing orders and commits after a connection error, timeout or rejected response. There are no automatic retries within a window.

Use **Pause agent requests** in Fleet or the pause menu to discard pending requests and prevent new ones until resumed. Already committed orders remain. A server may still finish work already received. Opening a dialog defers order application and new requests until it closes. Takeover, reconnect, scenario changes and scene destruction invalidate prior work. The host waits for all human and agent commitments before advancing the shared clock.

For programmatic connections call `game.ConnectAgent(sideId, new HttpFleetAgent(url, model, token), timeoutSeconds: 60)` after assigning a seat. Omit the model for plain HTTP. Pass a null provider to return to in-process control. The game owns and disposes an attached provider. A custom `IFleetAgent` runs off-thread and must only use its JSON input and cancellation token. Keep Unity and battle object access on the main thread. Use one controller per seat.
