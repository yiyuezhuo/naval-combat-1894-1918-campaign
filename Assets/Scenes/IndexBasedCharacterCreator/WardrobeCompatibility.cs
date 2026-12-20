using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NavalCombat.Unity;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;

namespace IndexedCharacters
{
    // Only constrain new choices. Explicit presets, saves and imported appearances stay intact.
    internal sealed class WardrobeCompatibility
    {
        [Serializable] sealed class Cut { public string name; public string[] recipes; }
        [Serializable] sealed class Pair { public string chest, legs; public bool allow; }
        [Serializable] sealed class Ornament { public string helmet; public string[] hair; public bool requireMatch; }
        [Serializable] sealed class Originals { public string parent; public string[] items; }
        [Serializable] sealed class Layer
        {
            public Cut[] cuts = Array.Empty<Cut>();
            public Pair[] cutPairs = Array.Empty<Pair>();
            public Pair[] recipePairs = Array.Empty<Pair>();
            public Ornament[] headwear = Array.Empty<Ornament>();
            public Originals[] originals = Array.Empty<Originals>();
        }

        readonly Dictionary<string, string> cuts = new(StringComparer.Ordinal);
        readonly Dictionary<(string, string), bool> cutPairs = new();
        readonly Dictionary<(string, string), bool> recipePairs = new();
        readonly Dictionary<string, HashSet<string>> hairstyles = new(StringComparer.Ordinal);
        readonly Dictionary<string, HashSet<string>> originals = new(StringComparer.Ordinal);

        static ContentFiles source;
        static WardrobeCompatibility current;
        internal static WardrobeCompatibility Current
        {
            get
            {
                var files = ContentFiles.Current;
                if (files == source) return current;
                var rules = new WardrobeCompatibility();
                // Preset matches are defaults. A compatibility layer can replace or clear each parent.
                rules.Apply(files.Text(IndexCharacterCreator.OriginalsFile));
                files.Merge(IndexCharacterCreator.CompatibilityFile, rules.Apply);
                current = rules;
                source = files;
                return rules;
            }
        }

        static Layer Parse(string json)
        {
            var layer = new Layer();
            JsonUtility.FromJsonOverwrite(json, layer);
            // Validate the entire layer before applying any overrides from a mod.
            bool Invalid(Pair p) => p == null || string.IsNullOrWhiteSpace(p.chest) || string.IsNullOrWhiteSpace(p.legs);
            if (layer.cuts == null || layer.cutPairs == null || layer.recipePairs == null || layer.headwear == null ||
                layer.cuts.Any(c => c == null || string.IsNullOrWhiteSpace(c.name) || c.recipes == null ||
                    c.recipes.Any(string.IsNullOrWhiteSpace)) ||
                layer.cutPairs.Any(Invalid) || layer.recipePairs.Any(Invalid) ||
                layer.headwear.Any(h => h == null || string.IsNullOrWhiteSpace(h.helmet) || h.hair == null ||
                    h.hair.Any(string.IsNullOrWhiteSpace)) ||
                layer.originals == null || layer.originals.Any(o => o == null || string.IsNullOrWhiteSpace(o.parent) ||
                    o.items == null || o.items.Any(string.IsNullOrWhiteSpace)))
                throw new InvalidDataException("Invalid wardrobe compatibility rule.");
            return layer;
        }

        void Apply(string json)
        {
            var layer = Parse(json);
            foreach (var cut in layer.cuts)
                foreach (string id in cut.recipes) cuts[id] = cut.name;
            foreach (var pair in layer.cutPairs) cutPairs[(pair.chest, pair.legs)] = pair.allow;
            foreach (var pair in layer.recipePairs) recipePairs[(pair.chest, pair.legs)] = pair.allow;
            foreach (var item in layer.headwear)
            {
                if (item.hair.Length == 0 && !item.requireMatch) hairstyles.Remove(item.helmet);
                else hairstyles[item.helmet] = new HashSet<string>(item.hair, StringComparer.Ordinal);
            }
            foreach (var entry in layer.originals)
                originals[entry.parent] = new HashSet<string>(entry.items, StringComparer.Ordinal);
        }

#if UNITY_EDITOR
        internal static string FilterForRelease(string json, ISet<string> recipes, bool originalsOnly = false)
        {
            var layer = Parse(json);
            bool changed = false;
            bool Keep(string id)
            {
                if (recipes.Contains(id)) return true;
                changed = true;
                return false;
            }
            string[] Retained(string[] ids) => ids.Where(Keep).ToArray();
            layer.originals = layer.originals.Where(o => Keep(o.parent)).ToArray();
            foreach (var o in layer.originals) o.items = Retained(o.items);
            // Empty manual overrides clear a default. Only omit empty rows from the defaults themselves.
            if (originalsOnly)
                return changed ? SerializeOriginals(layer.originals.Where(o => o.items.Length > 0)) : json;

            // cutPairs refers to cut names, not recipe IDs.
            foreach (var cut in layer.cuts) cut.recipes = Retained(cut.recipes);
            layer.recipePairs = layer.recipePairs.Where(p => Keep(p.chest) && Keep(p.legs)).ToArray();
            layer.headwear = layer.headwear.Where(h => Keep(h.helmet)).ToArray();
            foreach (var h in layer.headwear)
            {
                // An explicitly empty list clears a restriction. Filtering out every match must not do that.
                var retained = Retained(h.hair);
                if (h.hair.Length > 0 && retained.Length == 0) h.requireMatch = true;
                h.hair = retained;
            }
            return changed ? JsonUtility.ToJson(layer, true) : json;
        }

        // Store IDs only. Sort both levels so preset order and duplicate outfits cannot change the file.
        internal static string ExportOriginals(IEnumerable<string[]> wardrobes)
        {
            var index = UMAAssetIndexer.Instance;
            var pairs = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
            void Add(string parent, string item)
            {
                if (parent == null || item == null) return;
                if (!pairs.TryGetValue(parent, out var items))
                    pairs[parent] = items = new SortedSet<string>(StringComparer.Ordinal);
                items.Add(item);
            }
            foreach (var wardrobe in wardrobes)
            {
                if (wardrobe == null) continue;
                string chest = null, legs = null, hair = null, helmet = null;
                foreach (string id in wardrobe)
                {
                    if (string.IsNullOrEmpty(id)) continue;
                    switch (index.GetRecipe(id, false)?.wardrobeSlot)
                    {
                        case "Chest": chest = id; break;
                        case "Legs": legs = id; break;
                        case "Hair": hair = id; break;
                        case "Helmet": helmet = id; break;
                    }
                }
                Add(chest, legs);
                Add(hair, helmet);
            }
            return SerializeOriginals(pairs.Select(p => new Originals { parent = p.Key, items = p.Value.ToArray() }));
        }

        static string SerializeOriginals(IEnumerable<Originals> pairs)
        {
            var rows = pairs.Select(p => JsonUtility.ToJson(p));
            return "{\n  \"originals\": [\n    " + string.Join(",\n    ", rows) + "\n  ]\n}\n";
        }
#endif

        // Return null to keep the normal draw, including any originals in the full pool.
        internal List<T> OriginalPool<T>(UMATextRecipe parent, List<T> eligible, Func<T, UMATextRecipe> recipe)
        {
            if (!parent || eligible.Count == 0) return null;
            var rules = AppearanceRules.Current;
            float chance = parent.wardrobeSlot == "Chest" ? rules.originalLegsChance : rules.originalHelmetChance;
            if (chance <= 0f) return null;
            if (!originals.TryGetValue(parent.name, out var ids)) return null;
            var matches = eligible.Where(entry => recipe(entry) is { } item && ids.Contains(item.name)).ToList();
            return matches.Count > 0 && (chance >= 1f || UnityEngine.Random.value < chance) ? matches : null;
        }

        internal static string ParentSlot(string slot) => slot switch
        {
            "Helmet" => "Hair",
            "Legs" => "Chest",
            _ => null
        };

        internal bool Allows(UMATextRecipe parent, UMATextRecipe item)
        {
            if (item.wardrobeSlot == "Helmet")
                return !hairstyles.TryGetValue(item.name, out var hair) ||
                    (parent && hair.Contains(parent.name));

            if (item.wardrobeSlot != "Legs" || !parent) return true;
            if (parent.suppressWardrobeSlots?.Contains("Legs") == true) return false;
            if (recipePairs.TryGetValue((parent.name, item.name), out bool allow)) return allow;
            return !cuts.TryGetValue(parent.name, out string top) || !cuts.TryGetValue(item.name, out string bottom) ||
                !cutPairs.TryGetValue((top, bottom), out allow) || allow;
        }
    }
}
