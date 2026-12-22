using System;
using System.Linq;
using UnityEngine;

namespace Campaign3
{
    // In-memory state that follows the player into and out of the tactical scene.
    internal sealed class IncheonExercise
    {
        internal const int ContactDays = 2;
        internal const ActionType ContactType = ActionType.Cruiser;
        internal readonly ChartPort Sasebo, Busan, Incheon, Weihai;
        internal readonly int Japan, Qing;
        internal int Commander, Squadron, SecondFleet;
        internal Hull Yoshino, Naniwa, Akitsushima;
        internal Marines Marines;
        internal string BeforeBattle;

        internal IncheonExercise(NationalState state)
        {
            ChartPort Port(string key) => state.Ports.Single(p => p.Name == key);
            Sasebo = Port("Sasebo");
            Busan = Port("Fusan (Busan)");
            Incheon = Port("Chemulpo (Incheon)");
            Weihai = Port("Weihaiwei");
            Japan = state.Nations.Single(n => n.HistoricalKey == "JP").Id;
            Qing = state.Nations.Single(n => n.HistoricalKey == "CN").Id;
        }

        internal NationalState Retry()
        {
            var state = NationalState.DeserializeSave(BeforeBattle);
            state.Lesson = new IncheonExercise(state)
            {
                BeforeBattle = BeforeBattle, Commander = Commander, Squadron = Squadron,
                Marines = state.Corps.Single()
            };
            return state;
        }
    }

    internal sealed partial class NationalState
    {
        [NonSerialized] internal IncheonExercise Lesson;

        void SetUpIncheon()
        {
            var training = Lesson = new IncheonExercise(this);
            Player = training.Japan;
            int enemy = training.Qing;
            void Base(ChartPort p, int country)
            {
                p.Nation = Nations[country];
                p.Owner = p.Sovereign = p.OriginalOwner = country;
                p.OpeningAdministration = p.OpeningPolity = null;
            }
            Base(training.Busan, Player);
            Base(training.Incheon, enemy);
            foreach (var n in Nations)
            {
                var ports = Ports.Where(p => p.Owner == n.Id).ToList();
                if (ports.Count == 0) continue;
                if (n.CapitalPort.Owner != n.Id)
                {
                    n.CapitalPort = ports[0];
                    n.Capital = n.CapitalPort.Id;
                }
                n.BaseIncome = 1000 * ports.Count;
                n.Cash = n.BaseIncome * 12;
                n.Manpower = 30000;
                foreach (var port in ports)
                {
                    port.FundIncome = 1000;
                    port.ManpowerIncome = n.Manpower / 60 / ports.Count;
                }
            }

            Officer OfficerAt(int country, string name, Duty duty, int seat)
            {
                var officer = AddOfficer(country, Library.People.First(p => p.name.english == name));
                Assign(officer, duty, seat);
                return officer;
            }
            Hull Ship(ChartPort port, string name, bool grouped = true)
            {
                var design = Library.Designs.First(d => d.Specification.name.english == name);
                Nations[port.Owner].Designs.Add(design.Id);
                var hull = AddHull(port, design.Id);
                hull.Name = design.Specification.name.GetShortName();
                if (grouped) Group(hull);
                return hull;
            }
            training.Yoshino = Ship(training.Sasebo, "Yoshino");
            training.Naniwa = Ship(training.Sasebo, "Naniwa", grouped: false);
            training.Akitsushima = Ship(training.Busan, "Akitsushima");
            Ship(training.Weihai, "Chi Yuan");
            Ship(training.Weihai, "Kuang Yi");
            AssemblePortFleets(false);
            training.Squadron = FleetOf(training.Yoshino);
            training.SecondFleet = FleetOf(training.Akitsushima);
            Fleets.Single(f => f.Id == training.Squadron).Name = "First Flying Squadron";
            Fleets.Single(f => f.Id == training.SecondFleet).Name = "Fleet 2";
            training.Commander = OfficerAt(Player, "Tsuboi Kōzō", Duty.Reserve, 0).Id;
            OfficerAt(enemy, "Ding Ruchang", Duty.Fleet, Fleets.Single(f => f.Country == enemy).Id);
            string[] captains = { "Kamimura Hikonojō", "Tōgō Heihachirō", "Kawahara Yōichi" };
            string[] escorts = { "Fang Boqian", "Lin Taizen", "Ye Zugui" };
            foreach (var country in new[] { Player, enemy })
            {
                int i = 0;
                foreach (var division in Divisions.Where(d => d.Country == country))
                    OfficerAt(country, (country == Player ? captains : escorts)[i++], Duty.Division, division.Id);
            }
            training.Marines = NewCorps(training.Busan.Id);
            OfficerAt(Player, "Ōshima Yoshimasa", Duty.Marines, training.Marines.Id);
            for (int i = 0; i < 6; i++) AddRegiment(training.Busan.Id, training.Marines.Id, 0);

            UpdateControl(true);
            // Prior patrols left Japan just short of the required share. From here on
            // use normal daily control, battle transfers and embarkation checks.
            training.Incheon.Control[Player] = 245000;
            training.Incheon.Control[enemy] = 92000;
        }

        void AdvanceExercise()
        {
            var lesson = Lesson;
            // A prisoner joining at month-end must not interrupt a crossing or a landing.
            Notices.RemoveAll(n => n.JoinedOfficers is { Count: > 0 });
            if (lesson.BeforeBattle == null)
            {
                if (lesson.Marines.Prepared == 0 || !War(Player, lesson.Qing)) return;
                var port = lesson.Incheon;
                port.EncounterProgress = 100d * lesson.Marines.Prepared / IncheonExercise.ContactDays;
                if (lesson.Marines.Prepared < IncheonExercise.ContactDays) return;
                var ours = ShipsOf(Fleets.Single(f => f.Id == lesson.Squadron)).ToList();
                var theirs = Hulls.Where(h => h.Country == lesson.Qing).ToList();
                var action = SelectEncounter(port.Id, ours, theirs, IncheonExercise.ContactType);
                // Use both complete squadrons rather than the usual random detachment.
                action.A.Ships = ByDivisionLeadTonnage(ours).Select(h => h.Id).ToList();
                action.B.Ships = ByDivisionLeadTonnage(theirs).Select(h => h.Id).ToList();
                action.A.Commander = lesson.Commander;
                action.B.Commander = action.B.Planner;
                Battles.Add(action);
                lesson.BeforeBattle = JsonUtility.ToJson(this);
            }
            else
            {
                // Any remaining escort returns to the northern base after the action.
                var escort = Fleets.Find(f => f.Country == lesson.Qing);
                if (escort?.Port == lesson.Weihai.Id)
                    TransferFleet(escort, Ports.Single(p => p.Name == "Port Arthur (Lushun)").Id);
            }
        }
    }
}
