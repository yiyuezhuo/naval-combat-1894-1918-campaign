using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Campaign3
{
    internal sealed partial class NationalState
    {
        static readonly string[] NationNames =
        {
            "Arden",
            "Valora",
            "Istria",
            "Talmar",
            "Orinth",
            "Maravia",
            "Eldan",
            "Corven",
            "Nerith",
            "Sorelia",
            "Vesper",
            "Karsen",
            "Lusara",
            "Belisar",
            "Calden",
            "Meridia",
            "Alvara",
            "Doria",
            "Estara",
            "Galven",
            "Norvia",
            "Tirene",
            "Rovina",
            "Pelora",
            "Seldan",
            "Mirren",
            "Brelon",
            "Vardia",
            "Ostrel",
            "Carinth",
        };
        public static int MaxNationCount => NationNames.Length;

        void AssignNations(int count, int overseasPercent)
        {
            if (count < MinNationCount || count > MaxNationCount || count > Ports.Count / 4)
                throw new ArgumentOutOfRangeException(nameof(count));
            if (overseasPercent < 0 || overseasPercent > 100)
                throw new ArgumentOutOfRangeException(nameof(overseasPercent));
            string[] forms = { "Kingdom", "Republic", "Federation", "Empire" };
            var names = NationNames
                .Take(count <= 18 ? 18 : MaxNationCount)
                .OrderBy(_ => NextInt(int.MaxValue))
                .ToList();
            var unclaimed = new List<ChartPort>(Ports);
            float hue = (float)Roll();
            for (int i = 0; i < count; i++)
            {
                var seed =
                    i == 0
                        ? Pick(unclaimed)
                        : unclaimed
                            .OrderByDescending(p =>
                                Nations.Min(n =>
                                    WorldSeaChart.Miles(n.CapitalPort.Location, p.Location)
                                )
                            )
                            .First();
                var nation = new ChartNation
                {
                    Capital = seed.Id,
                    CapitalPort = seed,
                    Name = Pick(forms) + " of " + names[i],
                    Color = Color.HSVToRGB((hue + i * .618034f) % 1, .64f, .78f),
                    Secondary = Color.HSVToRGB((hue + i * .618034f + .38f) % 1, .58f, .44f),
                    FlagPattern = NextInt(6),
                };
                Nations.Add(nation);
                // Reserve neighbours for each core before the global nearest-centre assignment.
                foreach (
                    var p in unclaimed
                        .OrderBy(p => WorldSeaChart.Miles(seed.Location, p.Location))
                        .Take(4)
                        .ToList()
                )
                {
                    p.Nation = nation;
                    unclaimed.Remove(p);
                }
            }
            foreach (var p in unclaimed)
                p.Nation = Nations
                    .OrderBy(n => WorldSeaChart.Miles(n.CapitalPort.Location, p.Location))
                    .First();

            var ordered = Nations.OrderBy(_ => NextInt(int.MaxValue)).ToList();
            var transfers = new List<(ChartPort port, ChartNation recipient)>();
            int eligible = 0;
            for (int i = 0; i < count; i++)
            {
                var owner = ordered[i];
                var group = Ports
                    .Where(p => p.Nation == owner && p != owner.CapitalPort)
                    .OrderByDescending(p =>
                        WorldSeaChart.Miles(p.Location, owner.CapitalPort.Location)
                    )
                    .ToList();
                eligible += group.Count;
                // Round the cumulative quota so small countries together contribute their share.
                int quota = (eligible * overseasPercent + 50) / 100 - transfers.Count;
                foreach (var p in group.Take(quota))
                    transfers.Add((p, ordered[(i + 1) % count]));
            }
            foreach (var (port, recipient) in transfers)
            {
                port.Nation = recipient;
                port.Overseas = true;
            }
        }
    }
}
