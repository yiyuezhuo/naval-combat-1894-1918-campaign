using System;
using System.Collections.Generic;
using System.Linq;
using CoreUtils;

namespace Campaign3
{
    [Serializable]
    internal sealed class OfficerPoolFilter
    {
        public List<string> Batches = new();
        public List<LeaderBackground> Backgrounds = new();
        public bool IncludeUnclassified;
        public bool RequirePhoto;

        public static string Batch(Leader leader) => leader.introducedIn ?? string.Empty;

        public static OfficerPoolFilter All(IEnumerable<Leader> library) => new()
        {
            Batches = library.SelectMany(l => (l.additionalCollections ?? Enumerable.Empty<string>()).Prepend(Batch(l))).Distinct().ToList(),
            Backgrounds = Enum.GetValues(typeof(LeaderBackground)).Cast<LeaderBackground>().ToList(),
            IncludeUnclassified = true,
        };

        public bool Includes(Leader leader) =>
            (Batches.Contains(Batch(leader)) || leader.additionalCollections?.Any(Batches.Contains) == true) &&
            (!RequirePhoto || !string.IsNullOrWhiteSpace(leader.portraitReference?.path)) &&
            (leader.backgrounds == null || leader.backgrounds.Count == 0
                ? IncludeUnclassified : leader.backgrounds.Any(Backgrounds.Contains));
    }
}
