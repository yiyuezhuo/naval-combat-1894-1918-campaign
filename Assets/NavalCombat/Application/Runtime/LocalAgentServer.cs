using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace NavalCombat.Application;

// One loopback listener per battle. Only the main thread may touch the session or seat ports.
// Workers handle HTTP, parsing and serialization of detached observation records.
public sealed class LocalAgentServer : IDisposable
{
    const int MaxBody = 65536, MaxClients = 32;
    readonly BattleSession session;
    readonly HttpListener listener;
    readonly ConcurrentDictionary<string, Seat> grants = new();
    readonly ConcurrentQueue<Call> incoming = new();
    readonly List<Call> waiting = new();
    readonly CancellationTokenSource shutdown = new();
    readonly string authority;
    int active;
    public string BaseUrl { get; }
    public int Count => grants.Count;

    sealed record Seat(string Side, IBattleCommands Port);
    sealed record Reply(int Code, object Data);
    sealed record Call(string Token, string Route, DateTime At, AgentDecision Decision)
    {
        public readonly TaskCompletionSource<Reply> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly DateTime Deadline = DateTime.UtcNow.AddSeconds(20);
    }
    static Reply Error(int status, string error) => new(status, new { error });
    static readonly JsonSerializerSettings Json = new()
    {
        ContractResolver = new CamelCasePropertyNamesContractResolver(),
        Converters = { new StringEnumConverter() }
    };

    public LocalAgentServer(BattleSession session)
    {
        this.session = session ?? throw new ArgumentNullException(nameof(session));
        // Ask the OS for an ephemeral port. Retry if another process binds it first.
        for (int attempt = 0; ; attempt++)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            try
            {
                probe.Start();
                authority = "127.0.0.1:" + ((IPEndPoint)probe.LocalEndpoint).Port;
            }
            finally { probe.Stop(); }
            BaseUrl = "http://" + authority + "/api/v1/agent";
            listener = new HttpListener();
            listener.Prefixes.Add(BaseUrl + "/");
            try { listener.Start(); break; }
            catch (Exception ex) when (ex is HttpListenerException or SocketException)
            {
                listener.Close();
                if (attempt >= 3) throw;
            }
        }
        _ = Task.Run(Accept);
    }

    public void Connect(string side)
    {
        if (shutdown.IsCancellationRequested) throw new ObjectDisposedException(nameof(LocalAgentServer));
        var seat = new Seat(side, session.GetAgentCommands(side));
        byte[] bytes = new byte[32];
        using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
        Disconnect(side);
        grants[Convert.ToBase64String(bytes)] = seat;
    }

    string Key(string side) => grants.FirstOrDefault(x => x.Value.Side == side).Key;
    public bool Connected(string side) => Key(side) != null;
    public string ConnectionJson(string side)
    {
        var token = Key(side) ?? throw new InvalidOperationException("No local connection for this seat.");
        return JsonConvert.SerializeObject(new { baseUrl = BaseUrl, token });
    }

    public void Disconnect(string side)
    {
        var key = Key(side);
        if (key != null) grants.TryRemove(key, out _);
    }

    async Task Accept()
    {
        while (!shutdown.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync().ConfigureAwait(false); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                if (!listener.IsListening) return;
                continue;
            }
            _ = Serve(context);
        }
    }

    async Task Serve(HttpListenerContext context)
    {
        var response = context.Response;
        int count = Interlocked.Increment(ref active);
        try
        {
            Reply result;
            try
            {
                result = count <= MaxClients ? await Read(context.Request).ConfigureAwait(false)
                    : Error(503, "Server busy.");
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or FormatException or
                OverflowException or ArgumentException or InvalidCastException)
            {
                result = Error(400, "Invalid command body.");
            }
            response.StatusCode = result.Code;
            response.Headers["Cache-Control"] = "no-store";
            response.KeepAlive = false;
            if (result.Code == 204) return;
            var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(result.Data, Json));
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or HttpListenerException or ObjectDisposedException or
            OperationCanceledException or SocketException) { /* Client disconnected or battle closed. */ }
        finally
        {
            Interlocked.Decrement(ref active);
            try { response.Close(); }
            catch (Exception e) when (e is HttpListenerException or IOException or ObjectDisposedException) { }
        }
    }

    async Task<Reply> Read(HttpListenerRequest request)
    {
        if (!IPAddress.IsLoopback(request.RemoteEndPoint.Address) || request.Headers["Host"] != authority ||
            request.Headers["Origin"] != null) return Error(403, "Local clients only.");
        string auth = request.Headers["Authorization"];
        if (auth == null || !auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
            !grants.ContainsKey(auth.Substring(7))) return Error(401, "Invalid seat token.");
        if (!request.Url.AbsoluteUri.StartsWith(BaseUrl + "/", StringComparison.Ordinal) ||
            request.Url.Query.Length != 0) return Error(404, "Unknown route.");
        string route = request.Url.AbsoluteUri.Substring(BaseUrl.Length + 1);
        AgentDecision decision = null;
        DateTime at = default;
        if (request.HttpMethod == "POST")
        {
            string field;
            switch (route)
            {
                case "orders": case "orders/validate": field = "orders"; break;
                case "formation": case "formation/validate": field = "formation"; break;
                case "end-turn": field = null; break;
                default: return Error(404, "Unknown route.");
            }
            if (request.ContentLength64 is < 1 or > MaxBody) return Error(413, "Expected 1–65536 bytes.");
            if (!string.Equals(request.ContentType?.Split(';')[0].Trim(), "application/json",
                    StringComparison.OrdinalIgnoreCase)) return Error(415, "Expected application/json.");
            var bytes = new byte[(int)request.ContentLength64];
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            int n = 0;
            while (n < bytes.Length)
            {
                int read = await request.InputStream.ReadAsync(bytes, n, bytes.Length - n, timeout.Token).ConfigureAwait(false);
                if (read == 0) return Error(400, "Incomplete request.");
                n += read;
            }
            decision = AgentDecision.ParseLocal(new UTF8Encoding(false, true).GetString(bytes), field, out at);
        }
        else if (request.HttpMethod != "GET") return Error(405, "Use GET or POST.");

        var call = new Call(auth.Substring(7), route, at, decision);
        using var registration = shutdown.Token.Register(() => call.Result.TrySetCanceled());
        incoming.Enqueue(call);
        return await call.Result.Task.ConfigureAwait(false);
    }

    // Poll only readiness flags while waiting. Never block the simulation or advance time here.
    public void Pump(bool paused = false)
    {
        for (int i = 0; i < 16 && incoming.TryDequeue(out var call); i++) waiting.Add(call);
        for (int i = 0; i < waiting.Count;)
        {
            var call = waiting[i];
            Reply reply;
            try { reply = Dispatch(call, paused); }
            catch (InvalidOperationException) { reply = Error(409, "Unavailable in this seat or turn. Refresh the situation."); }
            catch (ArgumentException) { reply = Error(400, "Invalid request."); }
            catch (Exception) { reply = Error(500, "Unable to process request."); }
            if (reply == null) { i++; continue; }
            waiting.RemoveAt(i);
            call.Result.TrySetResult(reply);
        }
    }

    Reply Dispatch(Call call, bool paused)
    {
        if (!grants.TryGetValue(call.Token, out var seat) ||
            !session.IsCurrentAgent(seat.Side, seat.Port, out bool ready))
            return Error(401, "Seat revoked.");
        var port = seat.Port;
        bool running = session.Phase == BattlePhase.Running;
        bool open = running && !ready && !paused && !session.ResolvingTurn && !session.AwaitingEndDecision;
        if (call.Route == "wait-for-turn" && running && !open)
            return DateTime.UtcNow >= call.Deadline ? new(204, null) : null;
        if (DateTime.UtcNow >= call.Deadline) return Error(408, "Request expired.");
        if (call.Decision != null)
        {
            if (!open) return Error(409, "Orders are closed.");
            var d = call.Decision;
            switch (call.Route)
            {
                case "orders/validate": return new(200, port.ValidateOrders(call.At, d.Orders));
                case "orders": return new(200, port.SubmitOrders(call.At, d.Orders));
                case "formation/validate": return new(200, port.ValidateFormation(call.At, d.Formation));
                case "formation": return new(200, port.SubmitFormation(call.At, d.Formation));
                case "end-turn":
                    port.EndTurn(call.At);
                    return new(200, new { committed = true, at = call.At });
                default: return Error(404, "Unknown route.");
            }
        }

        BattleSituation Situation()
        {
            var view = port.GetSituation();
            return view with { OrdersOpen = open && view.OrdersOpen };
        }
        switch (call.Route)
        {
            case "wait-for-turn": case "situation": return new(200, Situation());
            case "formation": return new(200, port.GetFormation());
            case "weapons": return new(200, port.GetFleetFireStatus());
            case "contacts/memory": return new(200, port.GetContactMemory());
            case "turn-events": return new(200, port.GetTurnEvents());
            case "review": return new(200, port.GetCommandReview());
            case "snapshot":
                return new(200, new
                {
                    situation = Situation(), formation = port.GetFormation(), report = port.GetTurnEvents(),
                    memory = port.GetContactMemory(), review = port.GetCommandReview()
                });
        }
        var parts = call.Route.Split('/');
        if (parts.Length == 2 && parts[1].Length > 0)
        {
            if (parts[0] == "ships") return new(200, port.GetShipDetail(parts[1]));
            if (parts[0] == "fire-control") return new(200, port.GetFireControl(parts[1]));
        }
        return Error(404, "Unknown route.");
    }

    public void Dispose()
    {
        if (shutdown.IsCancellationRequested) return;
        grants.Clear();
        shutdown.Cancel();
        listener.Close();
        waiting.Clear();
    }
}
