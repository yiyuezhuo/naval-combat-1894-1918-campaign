using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Campaign3
{
    internal sealed partial class NationalState
    {
        internal double ActiveTons(int country) => Hulls.Where(h => h.Country == country && h.BuildDaysLeft <= 0).Sum(Tons);
        internal int StandingRegiments(int country) => Regiments.Count(r => r.Country == country && r.RecruitDaysLeft <= 0);
        internal static DateTime ArmsLimitExpiry(int signedDay) => Epoch.AddDays(signedDay).AddYears(5);
        internal IEnumerable<PeaceTreaty> ArmsTreaties(int country) => Treaties.Where(t => t.Payer == country
            && (t.ArmyKeep > 0 || t.NavyKeep > 0) && Date < ArmsLimitExpiry(t.Signed));

        internal bool CanSubjugate(CampaignWar w, int ruler)
        {
            int subject = w.Opponent(ruler);
            if (!CanProtect(ruler,subject)) return false;
            var home = w.Frontier.Where(e => e.Sovereign == subject).ToList();
            // The wartime seat may move. Use the capital at the time this country entered the war.
            return home.Any(e => e.Capital && w.Between(Ports[e.Port].Owner,subject))
                || Ports.Count(p => p.Sovereign == subject && w.Between(p.Owner,subject)) * 2
                    > Ports.Count(p => p.Sovereign == subject);
        }

        internal int NavyCeiling(int country, int keep) => (int)Math.Floor(ActiveTons(country) * keep / 100);
        internal int ArmyCeiling(int country, int keep) => StandingRegiments(country) * keep / 100;
        internal bool ShipRoom(int country, double tons, bool includeOrders = false)
        {
            var limits = ArmsTreaties(country).Where(t => t.NavyKeep > 0).ToList();
            if (limits.Count == 0) return true;
            double committed = includeOrders ? Hulls.Where(h => h.Country == country).Sum(Tons) : ActiveTons(country);
            return committed + tons <= limits.Min(t => t.NavyLimit);
        }
        internal bool RegimentRoom(int country, int count, bool includeOrders = false)
        {
            var limits = ArmsTreaties(country).Where(t => t.ArmyKeep > 0).ToList();
            if (limits.Count == 0) return true;
            int committed = includeOrders ? Regiments.Count(r => r.Country == country) : StandingRegiments(country);
            return committed + count <= limits.Min(t => t.ArmyLimit);
        }

        bool ValidRestrictions(CampaignWar w, PeaceTerms t)
        {
            int subject = w.Opponent(t.Beneficiary);
            bool ValidKeep(int keep) => keep == 0 || keep == 50 || keep == 75;
            return ValidKeep(t.ArmyKeep) && ValidKeep(t.NavyKeep)
                && (!t.Vassalize || CanSubjugate(w,t.Beneficiary))
                && (t.ArmyKeep == 0 || StandingRegiments(subject) > 0)
                && (t.NavyKeep == 0 || ActiveTons(subject) > 0)
                && ((!t.Vassalize && t.ArmyKeep == 0 && t.NavyKeep == 0)
                    || Ports.Any(p => p.Sovereign == subject && !t.Ports.Contains(p.Id)));
        }

        int RestrictionPrice(PeaceTerms t) => (t.Vassalize ? 80 : 0)
            + (t.ArmyKeep == 0 ? 0 : (100 - t.ArmyKeep) / 5)
            + (t.NavyKeep == 0 ? 0 : (100 - t.NavyKeep) / 2);

        void DescribeRestrictions(List<string> lines, CampaignWar w, PeaceTerms t)
        {
            int subject = w.Opponent(t.Beneficiary);
            if (t.Vassalize) lines.Add(F($"{Nations[subject].DisplayName} becomes a vassal of {Nations[t.Beneficiary].DisplayName}."));
            if (t.NavyKeep > 0) lines.Add(F($"Fleet limit: {NavyCeiling(subject,t.NavyKeep):N0} t ({t.NavyKeep}% retained)."));
            if (t.ArmyKeep > 0) lines.Add(F($"Army limit: {ArmyCeiling(subject,t.ArmyKeep)} regiments ({t.ArmyKeep}% retained)."));
            if (t.ArmyKeep > 0 || t.NavyKeep > 0)
                lines.Add(F($"Reduce forces by {Date.AddDays(90):yyyy-MM-dd}. Limits expire on {ArmsLimitExpiry(Day):yyyy-MM-dd}."));
        }

        void ApplyPeaceRestrictions(CampaignWar w, PeaceTerms t, PeaceTreaty treaty)
        {
            if (t.Vassalize) Protect(t.Beneficiary,treaty.Payer,true);
            if (t.ArmyKeep > 0 || t.NavyKeep > 0)
                ChangeOpinion(treaty.Payer,t.Beneficiary,-15,"Forced disarmament");
        }

        void EnforceArmsLimits()
        {
            var engagedShips = Battles.SelectMany(e => e.A.Ships.Concat(e.B.Ships)).ToHashSet();
            var embarked = Battles.Where(e => e.Type == ActionType.ArmyConvoy)
                .SelectMany(e => e.A.Auxiliaries.Concat(e.B.Auxiliaries)).Select(h => h.EmbarkedRegiment).ToHashSet();
            foreach (var t in Treaties.Where(t => (t.ArmyKeep > 0 || t.NavyKeep > 0) && Day >= t.Signed + 90 && Date < ArmsLimitExpiry(t.Signed)))
            {
                var retired = new List<string>();
                if (t.NavyKeep > 0)
                {
                    double total = ActiveTons(t.Payer);
                    if (total > t.NavyLimit)
                        foreach (var h in Hulls.Where(h => h.Country == t.Payer && h.BuildDaysLeft <= 0 && !engagedShips.Contains(h.Id))
                            .OrderBy(h => Spec(h).referenceYear).ThenByDescending(Tons).ThenBy(h => h.Id).ToArray())
                        {
                            retired.Add(h.Name);
                            total -= Tons(h);
                            Nations[t.Payer].Manpower += h.Crew;
                            Sink(h);
                            if (total <= t.NavyLimit) break;
                        }
                }
                if (t.ArmyKeep > 0)
                    foreach (var r in Regiments.Where(r => r.Country == t.Payer && r.RecruitDaysLeft == 0 && !embarked.Contains(r.Id))
                        .OrderBy(r => r.Men).ThenBy(r => r.Id).Take(Math.Max(0,StandingRegiments(t.Payer)-t.ArmyLimit)).ToArray())
                    {
                        retired.Add(r.DisplayName);
                        Nations[t.Payer].Manpower += r.Men;
                        Free(Duty.Colonel,r.Id);
                        Trips.RemoveAll(trip => trip.SingleRegiment && trip.Unit == r.Id);
                        Regiments.Remove(r);
                    }
                if (retired.Count == 0) continue;
                CleanDivisions();
                string message = F($"{Nations[t.Payer].DisplayName} retired the following units under the peace treaty: {string.Join(", ", retired)}");
                if (Player == t.Payer) Notify("Forced disarmament",message); else Log(message);
            }
        }
    }
}
