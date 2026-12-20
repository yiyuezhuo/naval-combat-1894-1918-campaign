using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Campaign3
{
    [Serializable]
    internal sealed class Fleet
    {
        public NavalCombatCore.ShipPaintScheme PaintScheme = NavalCombatCore.ShipPaintScheme.Auto;
        public int Id, Country, Port;
        public string Name;
        public string DisplayName => FormationName(Name);
    }

    // Explicitly picked rows at one port. Orders decide whether to include their children.
    internal sealed class FleetSelection
    {
        public readonly int Port;
        public readonly List<Fleet> Fleets;
        public readonly List<Division> Divisions;
        public readonly List<Hull> Ships;
        public int Count => Fleets.Count + Divisions.Count + Ships.Count;

        public FleetSelection(NationalState state, int port, HashSet<int> ids)
        {
            Port = port;
            Fleets = state.Fleets.Where(f => ids.Contains(f.Id) && f.Country == state.Player && f.Port == port).ToList();
            Divisions = state.Divisions.Where(d => ids.Contains(d.Id) && d.Country == state.Player && d.Port == port).ToList();
            Ships = state.Hulls.Where(h => ids.Contains(h.Id) && h.Country == state.Player && h.Port == port).ToList();
        }
    }

    internal sealed partial class NationalState
    {
        internal int FleetOf(Hull h) => Divisions.Find(d => d.Id == h.Division)?.Fleet ?? -1;

        internal IEnumerable<Hull> ShipsOf(Fleet fleet)
        {
            var divisions = Divisions.Where(d => d.Fleet == fleet.Id).Select(d => d.Id).ToHashSet();
            return Hulls.Where(h => divisions.Contains(h.Division));
        }

        void AssemblePortFleets(bool migrateOfficers)
        {
            foreach (var p in Ports)
            {
                var divisions = Divisions.Where(d => d.Port == p.Id && d.Country == p.Owner).ToList();
                var commander = migrateOfficers ? Assigned(Duty.Fleet, p.Id) : null;
                if (divisions.Count == 0)
                {
                    if (commander != null)
                        commander.Duty = Duty.Reserve;
                    continue;
                }
                var fleet = CreateFleet(divisions[0]);
                foreach (var d in divisions)
                    d.Fleet = fleet.Id;
                if (commander != null)
                    commander.Seat = fleet.Id;
            }
        }

        public Fleet CreateFleet(Division d)
        {
            if (d.Port < 0)
                return null;
            var fleet = NewFleet(d.Country, d.Port);
            d.Fleet = fleet.Id;
            RemoveEmptyFleets();
            return fleet;
        }

        Fleet NewFleet(int country, int port)
        {
            var fleet = new Fleet { Id = ++Serial, Country = country, Port = port,
                Name = NumberedName("Fleet", Fleets.Where(f => f.Country == country).Select(f => f.Name)) };
            Fleets.Add(fleet);
            return fleet;
        }

        public bool JoinFleet(Division d, Fleet target)
        {
            if (d.Port < 0 || (target != null && (d.Country != target.Country || d.Port != target.Port)))
                return false;
            d.Fleet = target?.Id ?? -1;
            RemoveEmptyFleets();
            return true;
        }

        public bool MergeFleet(Fleet source, Fleet target)
        {
            if (source == target || source.Port < 0 || source.Port != target.Port || source.Country != target.Country)
                return false;
            if (Assigned(Duty.Fleet, target.Id) == null && Assigned(Duty.Fleet, source.Id) is Officer chief)
                chief.Seat = target.Id;
            foreach (var d in Divisions.Where(d => d.Fleet == source.Id))
                d.Fleet = target.Id;
            RemoveEmptyFleets();
            return true;
        }

        internal Fleet SplitFleet(Fleet fleet)
        {
            if (fleet == null || fleet.Country != Player || fleet.Port < 0 || !Fleets.Contains(fleet)) return null;
            var units = Divisions.Where(d => d.Fleet == fleet.Id).ToList();
            if (units.Count < 2) return null;
            var sizes = units.Select(DivisionSize).ToArray();
            // Find the closest attainable half by ship count, using each whole division at most once.
            int half = sizes.Sum() / 2;
            var last = new int[half + 1];
            Array.Fill(last, -1);
            last[0] = 0;
            for (int i = units.Count - 1; i >= 0 && last[half] < 0; i--)
                for (int n = half; n >= sizes[i]; n--)
                    if (last[n] < 0 && last[n - sizes[i]] >= 0) last[n] = i;

            int count = Array.FindLastIndex(last, i => i >= 0);
            if (count == 0) return null;
            var split = new HashSet<Division>();
            while (count > 0)
            {
                int i = last[count];
                split.Add(units[i]);
                count -= sizes[i];
            }
            // Keep the first division and the existing commander in the original fleet.
            bool keepSplit = split.Contains(units[0]);
            var moving = units.Where(d => split.Contains(d) != keepSplit).ToList();
            var created = CreateFleet(moving[0]);
            created.PaintScheme = fleet.PaintScheme;
            foreach (var d in moving) d.Fleet = created.Id;
            return created;
        }

        const int DivisionCapacity = 6;

        internal List<Hull> SelectedShips(FleetSelection selection)
        {
            var fleets = selection.Fleets.Select(f => f.Id).ToHashSet();
            var divisions = selection.Divisions.Select(d => d.Id).ToHashSet();
            divisions.UnionWith(Divisions.Where(d => fleets.Contains(d.Fleet)).Select(d => d.Id));
            var ships = selection.Ships.ToHashSet();
            return Hulls.Where(h => divisions.Contains(h.Division) || ships.Contains(h)).ToList();
        }

        internal void DetachSelection(FleetSelection selection)
        {
            foreach (var d in selection.Divisions) d.Fleet = -1;
            DetachShips(selection.Ships);
        }

        internal void DetachShips(IEnumerable<Hull> ships)
        {
            foreach (var h in ships) h.Division = -1;
            CleanDivisions();
        }

        // Fill only matching divisions in the destination fleet. With no destination,
        // build fresh divisions under each ship's original fleet, including unassigned ships.
        List<Division> PlaceShips(IEnumerable<Hull> ships, Fleet destination)
        {
            var created = new List<Division>();
            var groups = ships.Where(h => h.Ready && (destination == null || FleetOf(h) != destination.Id))
                .GroupBy(h => (fleet: destination?.Id ?? FleetOf(h), type: Spec(h).type));
            foreach (var group in groups)
            {
                var open = destination == null ? new Queue<Division>() :
                    new Queue<Division>(Divisions.Where(d => d.Fleet == destination.Id && d.Type == group.Key.type
                        && DivisionSize(d) < DivisionCapacity));
                Division into = null;
                int space = 0;
                foreach (var h in group)
                {
                    if (space == 0)
                    {
                        if (open.Count > 0) into = open.Dequeue();
                        else
                        {
                            into = NewDivision(h, group.Key.fleet);
                            created.Add(into);
                        }
                        space = DivisionCapacity - DivisionSize(into);
                    }
                    h.Division = into.Id;
                    space--;
                }
            }
            // Keep a fleet alive if all of its old divisions were emptied by the same order.
            CleanDivisions();
            return created;
        }

        internal List<Division> CreateDivisions(FleetSelection selection) => PlaceShips(selection.Ships, null);

        internal Fleet AssignToFleet(FleetSelection selection, Fleet target)
        {
            if (selection.Port < 0) return null;
            if (target == null)
            {
                if (selection.Divisions.Count == 0 && !selection.Ships.Any(h => h.Ready)) return null;
                target = NewFleet(Player, selection.Port);
            }
            else
            {
                if (target.Port != selection.Port || target.Country != Player || !Fleets.Contains(target)) return null;
                foreach (var fleet in selection.Fleets)
                    if (fleet != target) MergeFleet(fleet, target);
            }
            foreach (var d in selection.Divisions) d.Fleet = target.Id;
            PlaceShips(selection.Ships, target);
            return target;
        }

        internal bool AssignToDivision(FleetSelection selection, Division target, out bool skipped)
        {
            skipped = false;
            if (target.Port < 0 || target.Port != selection.Port || target.Country != Player || !Divisions.Contains(target))
                return false;
            bool changed = false;
            foreach (var d in selection.Divisions)
            {
                if (d == target) continue;
                if (MergeDivisions(d, target)) changed = true;
                else skipped = true;
            }
            int space = DivisionCapacity - DivisionSize(target);
            foreach (var h in selection.Ships)
            {
                if (h.Division == target.Id) continue;
                if (space <= 0 || !h.Ready || Spec(h).type != target.Type)
                {
                    skipped = true;
                    continue;
                }
                h.Division = target.Id;
                space--;
                changed = true;
            }
            if (changed) CleanDivisions();
            return changed;
        }

        internal int DivisionSize(Division d) => Hulls.Count(h => h.Division == d.Id);

        public bool CanMergeDivisions(Division source, Division target) =>
            source != target && source.Port >= 0 && source.Port == target.Port
            && source.Country == target.Country && source.Type == target.Type
            && DivisionSize(source) + DivisionSize(target) <= DivisionCapacity;

        public bool MergeDivisions(Division source, Division target)
        {
            if (!CanMergeDivisions(source, target))
                return false;
            MoveDivisionShips(source, target, DivisionSize(source));
            CleanDivisions();
            return true;
        }

        void MoveDivisionShips(Division source, Division target, int count)
        {
            var ships = Hulls.Where(h => h.Division == source.Id).ToList();
            // Keep the source flagship with its commander when only some ships move.
            foreach (var h in ships.Skip(Math.Max(0, ships.Count - count)))
                h.Division = target.Id;
            if (count >= ships.Count && Assigned(Duty.Division, target.Id) == null
                && Assigned(Duty.Division, source.Id) is Officer commander)
                commander.Seat = target.Id;
        }

        public Fleet ConsolidatePort(int port, int country, Fleet preferred)
        {
            if (port < 0) return null;
            var fleets = Fleets.Where(f => f.Country == country && f.Port == port)
                .OrderByDescending(f => f == preferred)
                .ThenByDescending(f => Assigned(Duty.Fleet, f.Id) != null).ThenBy(f => f.Id).ToList();
            var survivor = fleets.FirstOrDefault();
            foreach (var source in fleets.Skip(1))
                MergeFleet(source, survivor);
            var divisions = Divisions.Where(d => d.Port == port && d.Country == country).ToList();
            foreach (var d in divisions)
                d.Fleet = survivor?.Id ?? -1;
            foreach (var type in divisions.GroupBy(d => d.Type))
            {
                var ordered = type.OrderByDescending(d => Assigned(Duty.Division, d.Id) != null)
                    .ThenByDescending(DivisionSize).ThenBy(d => d.Id).ToList();
                int last = ordered.Count - 1;
                for (int first = 0; first < last; first++)
                {
                    var target = ordered[first];
                    int space = DivisionCapacity - DivisionSize(target);
                    while (space > 0 && first < last)
                    {
                        var source = ordered[last];
                        int available = DivisionSize(source);
                        int move = Math.Min(space, available);
                        MoveDivisionShips(source, target, move);
                        space -= move;
                        if (move == available) last--;
                    }
                }
            }
            CleanDivisions();
            foreach (var ship in Hulls.Where(h => h.Country == country && h.Port == port && h.Division < 0 && h.BuildDaysLeft <= 0))
                AssignDivisionAtPort(ship);
            var local = Divisions.Where(d => d.Country == country && d.Port == port).ToList();
            if (local.Count == 0) return null;
            survivor ??= CreateFleet(local[0]);
            foreach (var d in local) d.Fleet = survivor.Id;
            return survivor;
        }

        void RemoveEmptyFleets()
        {
            var occupied = Divisions.Select(d => d.Fleet).ToHashSet();
            foreach (var fleet in Fleets.Where(f => !occupied.Contains(f.Id)).ToArray())
            {
                Free(Duty.Fleet, fleet.Id);
                Trips.RemoveAll(t => t.WholeFleet && t.Unit == fleet.Id);
                Fleets.Remove(fleet);
            }
        }

        void SetFleetPort(Fleet fleet, int port)
        {
            fleet.Port = port;
            foreach (var d in Divisions.Where(d => d.Fleet == fleet.Id))
                d.Port = port;
            foreach (var h in ShipsOf(fleet))
                h.Port = port;
        }

        public bool TransferFleet(Fleet fleet, int to, bool detachRepairs = false)
        {
            var members = ShipsOf(fleet).ToList();
            if (fleet.Port < 0 || fleet.Port == to || !MayStation(fleet.Country,Ports[to].Owner) || !CanDepart(members))
                return false;
            if (!StartTrip(new Transit { WholeFleet = true, Country = fleet.Country, Unit = fleet.Id,
                Origin = fleet.Port, Destination = to }))
                return false;
            // Detach only after a route has been found. Automatic transfers keep all-repair divisions together.
            if (detachRepairs)
            {
                if (members.Any(h => h.RepairDaysLeft > 0))
                    DetachShips(members.Where(h => h.RepairDaysLeft > 0));
            }
            else
            {
                foreach (var group in members.GroupBy(h => h.Division))
                {
                    if (group.All(h => !h.Ready))
                        Divisions.Find(d => d.Id == group.Key).Fleet = -1;
                    else
                        foreach (var h in group.Where(h => !h.Ready)) h.Division = -1;
                }
            }
            SetFleetPort(fleet, -1);
            return true;
        }

        internal static bool CanDepart(IEnumerable<Hull> members) =>
            members.Any(h => h.Ready) && members.All(h => h.Ready || h.RepairDaysLeft > 0);

        public bool TransferRegiment(Regiment r, int to, bool retreat = false)
        {
            if (!CanReorganize(r) || r.Port == to || !MayStation(r.Country,Ports[to].Owner))
                return false;
            var trip = new Transit { SingleRegiment = true, Country = r.Country, Unit = r.Id,
                Origin = r.Port, Destination = to, Retreat = retreat };
            if (!StartTrip(trip))
                return false;
            JoinCorps(r, null);
            r.Port = -1;
            CheckInterception(trip, Ports[trip.Origin]);
            return true;
        }

        public bool Redirect(Transit trip, int to)
        {
            if (!MayStation(trip.Country,Ports[to].Owner) || trip.Retreat || trip.InterceptionId != 0 && Battles.Any(e => e.Id == trip.InterceptionId))
                return false;
            var route = Chart.Route(trip.Position, Ports[to].Entrance);
            if (route == null || route.Count == 0)
                return false;
            trip.Path = route;
            trip.Next = 0;
            trip.Destination = to;
            if (trip.Army)
                ResetOrders(Corps.Find(c => c.Id == trip.Unit));
            return true;
        }

        internal string UnitName(Transit t) =>
            t.WholeFleet ? Fleets.Find(f => f.Id == t.Unit)?.DisplayName :
            t.SingleRegiment ? Regiments.Find(r => r.Id == t.Unit)?.DisplayName :
            t.Army ? Corps.Find(c => c.Id == t.Unit)?.DisplayName :
            t.IndependentShip ? Hulls.Find(h => h.Id == t.Unit)?.Name :
            Divisions.Find(d => d.Id == t.Unit)?.DisplayName;

        void ArriveFleet(Fleet f, ChartPort p)
        {
            SetFleetPort(f, p.Id);
            if (MayStation(f.Country,p.Owner))
                return;
            int refuge = Nearest(p.Id, f.Country);
            if (refuge >= 0 && TransferFleet(f, refuge))
                return;
            foreach (var ship in ShipsOf(f).ToArray())
                Sink(ship);
            CleanDivisions();
        }
    }
}
