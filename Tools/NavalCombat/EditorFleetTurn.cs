// Editor Pipeline script template used by editor_fleet.py. Every submission requires
// a new, timestamped decision. The one-shot observer only reads an assigned seat.
using System;
using System.IO;
using System.Linq;
using NavalCombat.Application;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

var game = UnityEngine.Object.FindAnyObjectByType<NavalCombat.Unity.NavalGame>();
if (!UnityEditor.EditorApplication.isPlaying || game == null || !game.Ready)
    throw new InvalidOperationException("Expected a running naval battle.");
var session = game.Session;
var folder = __FOLDER__;
var request = JObject.Parse(File.ReadAllText(Path.Combine(folder, "decision.json")));
string side = (string)request["side"];
var port = session.GetAgentCommands(side);
var json = new JsonSerializerSettings {
    ContractResolver = new CamelCasePropertyNamesContractResolver(),
    Converters = { new StringEnumConverter() }
};
string Encode(object value) => JsonConvert.SerializeObject(value, json);
var packet = Path.Combine(folder, "snapshot.json");
var error = Path.Combine(folder, "watch-error.txt");
var log = Path.Combine(folder, "turns.jsonl");
var now = port.GetSituation();
if (!now.Fog) throw new InvalidOperationException("Fog is required.");
object Snapshot(BattleSituation view) => new {
    situation = view, formation = port.GetFormation(), report = port.GetTurnEvents(),
    memory = port.GetContactMemory(), review = port.GetCommandReview(), observedUtc = DateTime.UtcNow
};
void Save(BattleSituation view)
{
    var path = packet + ".new";
    File.WriteAllText(path, Encode(Snapshot(view)));
    if (File.Exists(packet)) File.Delete(packet);
    File.Move(path, packet);
}
if (request["at"] == null)
{
    if (!now.OrdersOpen && now.Phase != "Ended") return new { error = "This seat is waiting." };
    Save(now);
    return new { observed = now.Time };
}
var at = (DateTime)request["at"];
if (at != now.Time || !now.OrdersOpen) return new { error = "Closed or stale turn. Check current observation." };
var orders = request["orders"].ToObject<BattleOrder[]>();
var formation = request["formation"]?.ToObject<FormationOrder>();
var check = port.ValidateOrders(at, orders);
if (check.Any(v => !v.Valid)) return new { error = "Orders rejected", rejected = check.Where(v => !v.Valid).ToArray() };
if (formation != null)
{
    var test = port.ValidateFormation(at, formation);
    if (!test.Valid) return new { error = test.Reason };
    if (orders.Any(o => o.Kind == BattleOrderKind.Follow || o.Kind == BattleOrderKind.Relative ||
        o.Kind == BattleOrderKind.Screen || o.Kind == BattleOrderKind.Course && test.Line.Skip(1).Contains(o.ShipId)))
        return new { error = "Do not mix a formation with links or helm changes to its followers." };
}
if ((bool)request["preview"]) return new { valid = true, count = orders.Length };
var entry = JObject.Parse(File.ReadAllText(packet));
if ((DateTime)entry["situation"]["time"] != at || (string)entry["situation"]["sideId"] != side)
    throw new InvalidOperationException("Missing matching observation.");
entry["intent"] = request["intent"];
entry["orders"] = request["orders"];
if (formation != null)
{
    var result = port.SubmitFormation(at, formation);
    if (!result.Applied) return new { error = result.Reason };
    entry["formationOrder"] = request["formation"];
    entry["formationResult"] = JObject.Parse(Encode(result));
}
var applied = port.SubmitOrders(at, orders);
if (applied.Any(v => !v.Applied))
{
    Save(port.GetSituation());
    return new { error = "Check current orders before correcting.", rejected = applied.Where(v => !v.Applied).ToArray() };
}
entry["results"] = JArray.Parse(Encode(applied));
port.EndTurn(at);
entry["commit"] = new JObject { ["at"] = at, ["committed"] = true, ["utc"] = DateTime.UtcNow };
File.AppendAllText(log, entry.ToString(Formatting.None) + Environment.NewLine);

// Return immediately so the other commander can use the Editor. Only sample the next
// planning pause or final report. No command or decision runs in this callback.
void Observe()
{
    try
    {
        if (!UnityEditor.EditorApplication.isPlaying || game == null || game.Session != session)
            throw new InvalidOperationException("The original battle is closed.");
        if (session.ResolvingTurn || session.AwaitingEndDecision) return;
        if (session.Phase == BattlePhase.Running && session.FleetSeats.Any(x => x.SideId == side && x.Ready)) return;
        var view = port.GetSituation();
        if (!view.OrdersOpen && view.Phase == "Running") return;
        UnityEditor.EditorApplication.update -= Observe;
        Save(view);
    }
    catch (Exception ex)
    {
        UnityEditor.EditorApplication.update -= Observe;
        File.WriteAllText(error, ex.Message);
    }
}
UnityEditor.EditorApplication.update += Observe;
return new { committed = true, at, count = applied.Length };
