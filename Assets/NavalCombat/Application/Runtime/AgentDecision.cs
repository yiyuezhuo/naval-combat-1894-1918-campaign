using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NavalCombat.Application;

sealed record AgentDecision(string Intent, BattleOrder[] Orders, FormationOrder Formation)
{
    static JObject Object(JToken token, params string[] keys)
    {
        if (token is not JObject obj || obj.Properties().Any(p => !keys.Contains(p.Name)))
            throw new InvalidDataException("Expected a command object with supported fields.");
        return obj;
    }

    static string StringValue(JToken token) => token?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)token)
        ? (string)token : throw new InvalidDataException("Missing or empty command string.");

    static T Choice<T>(JToken token) where T : struct, Enum
    {
        var s = StringValue(token);
        return Enum.TryParse<T>(s, out var value) && Enum.IsDefined(typeof(T), value) && value.ToString() == s
            ? value : throw new InvalidDataException("Invalid command name or setting.");
    }

    static double? Number(JToken token)
    {
        if (token == null) return null;
        if (token.Type is not (JTokenType.Float or JTokenType.Integer) || !double.IsFinite((double)token))
            throw new InvalidDataException("Expected a finite number.");
        return (double)token;
    }

    static BattleOrder Order(JToken token, Func<string, string> resolve)
    {
        var kind = Choice<BattleOrderKind>((token as JObject)?["kind"]);
        string[] extra = kind switch
        {
            BattleOrderKind.Course => new[] { "heading", "knots" },
            BattleOrderKind.Relative => new[] { "targetId", "yards", "bearing", "absolute" },
            BattleOrderKind.Follow => new[] { "targetId", "yards" },
            BattleOrderKind.ManualBattery => new[] { "targetId", "battery" },
            BattleOrderKind.FireDoctrine => new[] { "doctrine" },
            BattleOrderKind.ClearConstraint => Array.Empty<string>(),
            _ => new[] { "targetId" }
        };
        var o = Object(token, extra.Append("kind").Append("shipId").ToArray());
        if (o["absolute"] is { Type: not JTokenType.Boolean } || o["battery"] is { Type: not JTokenType.Integer })
            throw new InvalidDataException("Invalid bearing mode or battery index.");
        return new(kind, resolve(StringValue(o["shipId"])),
            extra.Contains("targetId") ? resolve(StringValue(o["targetId"])) : null,
            Number(o["heading"]), Number(o["knots"]), Number(o["yards"]), Number(o["bearing"]),
            (bool?)o["absolute"] ?? false, o["doctrine"] == null ? null : Choice<DoctrineSetting>(o["doctrine"]),
            (int?)o["battery"]);
    }

    static JObject Read(string json, params string[] keys)
    {
        using var reader = new JsonTextReader(new StringReader(json))
            { MaxDepth = 12, DateParseHandling = DateParseHandling.None };
        var root = Object(JObject.Load(reader, new JsonLoadSettings
        {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
        }), keys);
        if (reader.Read()) throw new InvalidDataException("Trailing content.");
        return root;
    }

    public static AgentDecision Parse(string json, string requestId, Func<string, string> resolve)
    {
        var root = Read(json, "requestId", "intent", "orders", "formation");
        if (StringValue(root["requestId"]) != requestId)
            throw new InvalidDataException("Unexpected or stale response ID.");
        return Commands(root, resolve);
    }

    // The local API uses the IDs and clock in the seat's view, without model aliases.
    public static AgentDecision ParseLocal(string json, string field, out DateTime at)
    {
        var root = field == null ? Read(json, "at") : Read(json, "at", field);
        if (!DateTime.TryParseExact(StringValue(root["at"]), "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out at))
            throw new InvalidDataException("Expected a situation timestamp.");
        if (field == "formation" && root[field] is not JObject)
            throw new InvalidDataException("Expected a formation.");
        if (field != "orders") root["orders"] = new JArray();
        return Commands(root, id => id);
    }

    static AgentDecision Commands(JObject root, Func<string, string> resolve)
    {
        if (root["orders"] is not JArray orders || orders.Count > 256)
            throw new InvalidDataException("Expected an orders array of up to 256 entries.");
        var intent = root["intent"]?.Type == JTokenType.String ? (string)root["intent"] :
            root["intent"] == null ? "" : throw new InvalidDataException("Intent must be text.");
        if (intent.Length > 400) throw new InvalidDataException("Intent exceeds 400 characters.");
        FormationOrder formation = null;
        if (root["formation"] is { Type: not JTokenType.Null } f)
        {
            var obj = Object(f, "action", "shipIds", "spacingYards", "minimumKnots", "damageLimitPercent");
            var action = Choice<FormationAction>(obj["action"]);
            if (obj["shipIds"] is not JArray ids || ids.Count > 256 || action == FormationAction.Regroup && ids.Count != 1)
                throw new InvalidDataException("Invalid formation membership.");
            if (action != FormationAction.Regroup && (obj["minimumKnots"] != null || obj["damageLimitPercent"] != null))
                throw new InvalidDataException("Thresholds require Regroup.");
            formation = new(action, ids.Select(t => resolve(StringValue(t))).ToArray(),
                Number(obj["spacingYards"]) ?? 500, Number(obj["minimumKnots"]), Number(obj["damageLimitPercent"]));
        }
        return new(intent, orders.Select(x => Order(x, resolve)).ToArray(), formation);
    }

    public string Validate(IBattleCommands port, DateTime time)
    {
        if (Formation != null)
        {
            var plan = port.ValidateFormation(time, Formation);
            if (!plan.Valid) return plan.Reason;
            // Changing predecessors in the same batch invalidates a link check made on the old tree.
            if (Orders.Any(x => x.Kind is BattleOrderKind.Follow or BattleOrderKind.Relative or BattleOrderKind.Screen ||
                x.Kind == BattleOrderKind.Course && plan.Line.Skip(1).Contains(x.ShipId)))
                return "Do not mix formation edits with new links or courses for followers.";
        }
        var rejected = port.ValidateOrders(time, Orders).FirstOrDefault(r => !r.Valid);
        return rejected == null ? null : $"Order {rejected.Index + 1}: {rejected.Reason}";
    }
}
