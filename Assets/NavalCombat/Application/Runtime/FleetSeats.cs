using NavalCombatCore;

namespace NavalCombat.Application;

public enum FleetController { Human, BuiltInAI, Agent }
public sealed record FleetSeat(string SideId, FleetController Controller);
public sealed record FleetSeatStatus(string SideId, FleetController Controller, bool Ready);

public sealed partial class BattleSession
{
    // One simulation and clock. Each port owns a private player perspective, never a second simulation.
    // A port cannot change sides, run the clock directly or inspect another port's outstanding orders.
    sealed class SeatPort : IBattleCommands
    {
        readonly BattleSession host;
        internal readonly BattleSession View;
        internal FleetController Controller { get; }
        internal bool Ready;
        internal string Side => View.PlayerRootGroupId;

        internal SeatPort(BattleSession host, string side, FleetController controller, BattleSession view = null)
        {
            this.host = host;
            Controller = controller;
            View = view ?? new BattleSession(host.scenarioDataSource)
            {
                GameState = host.GameState, PlayerRootGroupId = side, PlayerCommandObjectId = side,
                ParticipationMode = BattleParticipationMode.FleetCommand, Phase = BattlePhase.Running
            };
        }

        BattleSession Access(bool write = false)
        {
            if (!host.ports.TryGetValue(Side, out var current) || current != this ||
                Controller == FleetController.Human && Side != host.PlayerRootGroupId)
                throw new InvalidOperationException("This command seat is no longer active.");
            if (write && (Ready || host.ResolvingTurn))
                throw new InvalidOperationException("This fleet has already committed its orders.");
            View.Phase = host.Phase;
            View.Speed = host.Speed;
            View.pendingEnd = host.pendingEnd;
            return View;
        }

        public BattleSituation GetSituation()
        {
            var situation = Access().GetSituation();
            return situation with
            {
                Controller = Controller, Ready = Ready, Resolving = host.ResolvingTurn,
                OrdersOpen = situation.OrdersOpen && !Ready && !host.ResolvingTurn
            };
        }
        public FormationStation[] GetFormation(string rootId = null) => Access().GetFormation(rootId);
        public ShipDetail GetShipDetail(string id) => Access().GetShipDetail(id);
        public GunSolution[] GetFireControl(string id) => Access().GetFireControl(id);
        public FleetFireStatus[] GetFleetFireStatus() => Access().GetFleetFireStatus();
        public TurnReport GetTurnEvents() => Access().GetTurnEvents();
        public ContactEstimate[] GetContactMemory() => Access().GetContactMemory();
        public CommandReview GetCommandReview() => Access().GetCommandReview();
        public OrderResult[] ValidateOrders(DateTime at, IReadOnlyList<BattleOrder> orders) =>
            Access(true).ValidateOrders(at, orders);
        public OrderResult[] SubmitOrders(DateTime at, IReadOnlyList<BattleOrder> orders) =>
            Access(true).SubmitOrders(at, orders);
        public FormationResult ValidateFormation(DateTime at, FormationOrder order) => Access(true).ValidateFormation(at, order);
        public FormationResult SubmitFormation(DateTime at, FormationOrder order) => Access(true).SubmitFormation(at, order);

        public void EndTurn(DateTime at)
        {
            Access(true).RequireCommandWindow(at);
            Ready = true;
            host.CommitFleet();
        }
    }

    readonly Dictionary<string, SeatPort> ports = new();
    readonly List<string> seatOrder = new();
    public bool UsesFleetTurns => ports.Count > 0;
    public bool ResolvingTurn { get; private set; }
    public bool HumanCanPlan => UsesFleetTurns && Phase == BattlePhase.Running && !ResolvingTurn && !AwaitingEndDecision &&
        ports.TryGetValue(PlayerRootGroupId, out var p) && p.Controller == FleetController.Human && !p.Ready;
    public IReadOnlyList<FleetSeatStatus> FleetSeats => seatOrder.Select(side =>
        ports.TryGetValue(side, out var p) ? new FleetSeatStatus(side, p.Controller, p.Ready)
            : new FleetSeatStatus(side, FleetController.BuiltInAI, true)).ToArray();

    public IBattleCommands GetAgentCommands(string sideId) =>
        ports.TryGetValue(sideId, out var p) && p.Controller == FleetController.Agent
            ? p : throw new InvalidOperationException("No agent is assigned to that fleet.");

    internal bool IsCurrentAgent(string sideId, IBattleCommands port, out bool ready)
    {
        ready = ports.TryGetValue(sideId, out var current) && current.Ready;
        return current == port && current?.Controller == FleetController.Agent;
    }

    public IBattleCommands HumanCommands => HumanCanPlan ? ports[PlayerRootGroupId] :
        throw new InvalidOperationException("No human seat is planning.");

    public void StartFleetBattle(IReadOnlyList<FleetSeat> seats)
    {
        if (Phase != BattlePhase.Briefing) throw new InvalidOperationException("Select seats at the briefing.");
        var roots = RootGroups;
        if (seats == null || seats.Count != roots.Count || seats.Any(x => x == null ||
            !Enum.IsDefined(typeof(FleetController), x.Controller)) ||
            roots.Any(root => seats.Count(x => x.SideId == root.objectId) != 1))
            throw new ArgumentException("Assign exactly one controller to each scenario fleet.");
        if (seats.All(x => x.Controller == FleetController.BuiltInAI))
        {
            StartObserverBattle();
            return;
        }

        ClearFleetSeats();
        foreach (var root in roots)
        {
            var side = root.objectId;
            var controller = seats.Single(x => x.SideId == side).Controller;
            seatOrder.Add(side);
            SetAllAiDoctrine(root);
            if (controller != FleetController.BuiltInAI)
            {
                SetDoctrineValue(root.doctrine.maneuverAutomaticType, DoctrineSetting.Manual);
                ports.Add(side, new SeatPort(this, side, controller));
            }
            foreach (var member in root.Walk<IShipGroupMember>())
            {
                if (ReferenceEquals(member, root)) continue;
                SetDoctrineValue(member.doctrine.maneuverAutomaticType, DoctrineSetting.Inherited);
                if (controller == FleetController.BuiltInAI)
                {
                    SetAllAiDoctrine(member);
                    if (member is ShipLog { pausedTorpedoManeuver: not null } ship) RestoreTorpedoPlan(ship);
                }
            }
        }
        ParticipationMode = BattleParticipationMode.FleetCommand;
        SelectPlanningSide();
        BeginBattle(PlayerRootGroupId, true);
    }

    // Recovery for an unconnected agent. Preserve its orders and memory, invalidate its previous handle.
    public void TakeOverAgent(string side)
    {
        if (Phase != BattlePhase.Running || ResolvingTurn || AwaitingEndDecision ||
            !ports.TryGetValue(side, out var p) || p.Controller != FleetController.Agent || p.Ready)
            throw new InvalidOperationException("Only a pending agent can be taken over.");
        ports[side] = new SeatPort(this, side, FleetController.Human, p.View);
        if (!HumanCanPlan) SelectPlanningSide();
        NotifyChanged();
    }

    void SelectPlanningSide()
    {
        var next = seatOrder.FirstOrDefault(id => ports.TryGetValue(id, out var seat) &&
            seat.Controller == FleetController.Human && !seat.Ready);
        // Keep the last human's view while waiting. Never show them the other side's map.
        next ??= ports.ContainsKey(PlayerRootGroupId ?? "") ? PlayerRootGroupId : seatOrder.First(ports.ContainsKey);
        if (next != PlayerRootGroupId) SelectedObjectId = null;
        PlayerCommandObjectId = PlayerRootGroupId = next;
    }

    void CommitFleet()
    {
        if (ports.Values.Any(x => !x.Ready))
        {
            SelectPlanningSide();
            NotifyChanged();
            return;
        }
        ResolvingTurn = true;
        foreach (var p in ports.Values) p.View.BeginTurnCapture();
        timedSecondsRemaining = 120;
        SetSimulationSpeed(LastNonPausedSpeed ?? SimulationSpeed.Maximum);
    }

    void CompleteFleetTurn()
    {
        if (!ResolvingTurn || Phase == BattlePhase.Running && !AwaitingEndDecision && timedSecondsRemaining > 0) return;
        foreach (var p in ports.Values)
        {
            p.View.Phase = Phase;
            p.View.Speed = SimulationSpeed.Paused;
            p.View.CompleteCommandTurn();
            p.Ready = false;
        }
        ResolvingTurn = false;
        if (Phase == BattlePhase.Running) SelectPlanningSide();
    }

    void ClearFleetSeats()
    {
        foreach (var p in ports.Values) p.View.ResetCommandTurn();
        ports.Clear();
        seatOrder.Clear();
        ResolvingTurn = false;
        remembered.Clear();
    }
}
