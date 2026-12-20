using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CoreUtils;
using UnityEngine;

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

    // Versions 1 and 2 wrote each historical index exactly once, either in Pool or in People.
    // These saves predate a separate library version. Their total distinguishes the shipped rosters.
    [Serializable]
    internal sealed class LegacyOfficerRoster
    {
        [Serializable]
        public sealed class Entry { public int Id, Source; }
        public List<Entry> People;
        public List<int> Pool;

        public void Migrate(NationalState state)
        {
            state.OfficerFilter = null;
            var frozen = Resources.Load<TextAsset>("Campaign3/LegacyOfficerIds").text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            const string oldFarie = "9895d701-427f-5f38-a2a2-ce59569a0caa";
            const string farie = "45e27daa-0f3e-571f-b02f-70d2a889c694";
            var used = People.Where(p => p.Source >= 0).Select(p => p.Source).ToList();
            int count = Pool.Count + used.Count;
            IEnumerable<string> layout = count switch
            {
                454 => frozen.Take(454),                 // Original library
                630 => frozen,                           // Royal Navy expansion
                629 => frozen.Where(id => id != oldFarie), // After the Farie merge
                _ => throw new InvalidDataException($"Unrecognized legacy officer library ({count} entries)."),
            };
            var ids = layout.Select(id => id == oldFarie ? farie : id).ToArray();
            if (ids.Length != count || !used.Concat(Pool).OrderBy(i => i).SequenceEqual(Enumerable.Range(0, count)))
                throw new InvalidDataException("Invalid legacy officer indices.");
            var byOfficer = People.ToDictionary(p => p.Id);
            foreach (var officer in state.People)
            {
                int source = byOfficer[officer.Id].Source;
                officer.TemplateId = source < 0 ? null : ids[source];
            }
            // The pool is drawn from the end. Keep the next occurrence of a merged identity.
            var assigned = state.People.Select(p => p.TemplateId).ToHashSet();
            state.RemainingTemplates = Pool.AsEnumerable().Reverse().Select(i => ids[i])
                .Where(assigned.Add).Reverse().ToList();
        }
    }
}
