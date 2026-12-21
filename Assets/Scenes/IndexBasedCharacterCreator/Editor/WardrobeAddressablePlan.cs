using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;

namespace IndexedCharacters.Editor
{
    // Extend UMA's generated group only for the lifetime of the release build.
    internal sealed class WardrobeAddressablePlan
    {
        sealed class Entry
        {
            internal readonly string guid;
            internal readonly AssetItem[] items;
            internal readonly SortedSet<string> labels = new(StringComparer.Ordinal);
            internal readonly SortedSet<string> dependents = new(StringComparer.Ordinal);
            internal readonly string address;

            internal Entry(string guid, AssetItem[] items, string address = null)
            {
                this.guid = guid;
                this.items = items;
                this.address = address ?? AssetItem.AddressableFolder + items[0]._Type.Name + "-" + items[0]._Name;
            }
        }

        readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);
        readonly Dictionary<string, (string name, UMAMaterial reference)> overlayMaterials = new(StringComparer.Ordinal);
        readonly AddressableAssetGroup group;
        internal bool HasEntries => entries.Count != 0 || overlayMaterials.Count != 0;
        internal string GroupPath => AssetDatabase.GetAssetPath(group);
        internal IEnumerable<string> OverlayFiles => overlayMaterials.Keys;
        internal IEnumerable<string> CacheKeys => entries.Values.Select(m =>
            $"{m.guid}|{m.address}|{string.Join(";", m.dependents)}|{string.Join(";", m.labels)}")
            .Concat(overlayMaterials.Select(m => $"{(m.Value.reference ? "bundle" : "local")}|{m.Key}|{m.Value.name}"));

        internal WardrobeAddressablePlan(UMAAssetIndexer index, AddressableAssetSettings settings, WardrobeReleasePlan release)
        {
            if (!settings) return;
            group = settings.FindGroup("UMA_SharedItems");
            var schema = group ? group.GetSchema<BundledAssetGroupSchema>() : null;
            if (!schema || !schema.IncludeInBuild) return;
            if (schema.BundleMode != BundledAssetGroupSchema.BundlePackingMode.PackSeparately)
            {
                UnityEngine.Debug.LogWarning("Skipping on-demand wardrobe assets because UMA_SharedItems does not use Pack Separately.");
                return;
            }

            var retained = index.SerializedItems.Where(i => i != null && !i.isInvalid &&
                !release.paths.Contains(i._Path) && !release.guids.Contains(i._Guid)).ToArray();
            var materials = retained.Where(i => i._Type == typeof(UMAMaterial)).ToArray();
            var indexed = materials.ToLookup(i => i._Path);
            var byName = materials.ToLookup(i => i._Name, i => i._Path);
            var nameOnly = new List<(string overlay, string path, UMAMaterial material)>();
            var keepLocal = new HashSet<string>(StringComparer.Ordinal);
            var textureUsers = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            void TrackTextures(string bundleRoot, IEnumerable<string> dependencies)
            {
                foreach (string path in dependencies)
                {
                    if (AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(UnityEngine.Texture2D)) continue;
                    if (!textureUsers.TryGetValue(path, out var users))
                        textureUsers.Add(path, users = new HashSet<string>(StringComparer.Ordinal));
                    users.Add(bundleRoot);
                }
            }

            foreach (var overlays in retained.Where(i => i._Type == typeof(OverlayDataAsset)).GroupBy(i => i._Path))
            {
                var overlay = AssetDatabase.LoadAssetAtPath<OverlayDataAsset>(overlays.Key);
                if (!overlay) continue;
                var dependencies = AssetDatabase.GetDependencies(overlays.Key, false);
                string overlayGuid = AssetDatabase.AssetPathToGUID(overlays.Key);
                var source = settings.FindAssetEntry(overlayGuid);
                bool local = overlays.Any(i => i.Ignore || i.IsAlwaysLoaded || i.IsResource);
                Entry pending = null;
                if (!local && (source == null || source.parentGroup == group) &&
                    release.placeholderLabels.TryGetValue(overlays.Key, out var labels))
                {
                    pending = new Entry(overlayGuid, overlays.ToArray(), source?.address);
                    if (source != null) pending.labels.UnionWith(source.labels);
                    pending.labels.UnionWith(labels);
                    pending.labels.Add("UMA_Base");
                    pending.labels.Add(UMASettings.AddrDefaultLabel);
                    entries.Add(overlays.Key, pending);
                }
                bool packed = pending != null || (!local && source?.parentGroup == group &&
                    source.labels.Count != 0 && overlays.All(i => i.IsAddressable));
                if (pending != null || source?.parentGroup == group)
                    TrackTextures(overlays.Key, dependencies);

                var material = overlay.material;
                string path = material ? AssetDatabase.GetAssetPath(material) : null;
                // UMA can strip the material reference and GetMaterial() can repopulate it
                // in memory. Resolve the saved name independently of the Editor's cache.
                bool stripped = !material || !dependencies.Contains(path);
                if (stripped)
                {
                    var matches = byName[overlay.materialName].Distinct().Take(2).ToArray();
                    path = matches.Length == 1 ? matches[0] : null;
                    material = path == null ? null : AssetDatabase.LoadAssetAtPath<UMAMaterial>(path);
                    if (!material)
                    {
                        keepLocal.Add(overlay.materialName);
                        continue;
                    }
                }
                if (!IsWardrobeMaterial(material, path))
                {
                    if (stripped) keepLocal.Add(overlay.materialName);
                    // Clear cached references as well as saved ones. UMA can populate a
                    // name-only overlay in memory before the bundle writer reads it.
                    string materialGuid = AssetDatabase.AssetPathToGUID(path);
                    if (packed && !string.IsNullOrEmpty(material.name) &&
                        byName[material.name].All(p => p == path) &&
                        indexed[path].Any(i => i._Guid == materialGuid && i._Name == material.name &&
                            !i.Ignore && !i.IsAddressable) &&
                        settings.FindAssetEntry(materialGuid, true) == null)
                        overlayMaterials.Add(overlays.Key, (material.name, null));
                    continue;
                }

                if (!packed)
                {
                    keepLocal.Add(material.name);
                    continue;
                }
                if (!entries.TryGetValue(path, out var entry))
                {
                    var items = indexed[path].ToArray();
                    string guid = AssetDatabase.AssetPathToGUID(path);
                    if (items.Length == 0 || settings.FindAssetEntry(guid) != null ||
                        items.Any(i => i.Ignore || i.IsAlwaysLoaded || i.IsAddressable ||
                            i._Name != material.name || i._Guid != guid)) continue;
                    entries.Add(path, entry = new Entry(guid, items));
                }
                entry.dependents.Add(overlayGuid);
                entry.labels.UnionWith(pending != null ? pending.labels : source.labels);
                if (stripped) nameOnly.Add((overlays.Key, path, material));
            }
            foreach (var item in materials)
                if (keepLocal.Contains(item._Name))
                    entries.Remove(item._Path);
            // Make the material a bundle dependency regardless of label load order.
            foreach (var item in nameOnly)
                if (entries.ContainsKey(item.path))
                    overlayMaterials.Add(item.overlay, (item.material.name, item.material));

            // Each packed UMAMaterial owns its embedded Unity materials. Count that bundle
            // once, even if several overlays or material passes use the same fabric.
            foreach (string root in entries.Keys.Where(indexed.Contains))
            {
                foreach (string path in AssetDatabase.GetDependencies(root, false))
                {
                    if (AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(UnityEngine.Material) ||
                        settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(path), true) != null) continue;
                    TrackTextures(root, AssetDatabase.GetDependencies(path, false));
                }
            }
            AddSharedTextures(settings, textureUsers, retained);
        }

        void AddSharedTextures(AddressableAssetSettings settings, Dictionary<string, HashSet<string>> textureUsers,
            AssetItem[] retained)
        {
            // Direct texture references load these bundles as dependencies. They don't need
            // UMA labels or index entries, which would also require unique texture names.
            foreach (var pair in textureUsers)
            {
                // Existing UMA overlays are separate bundle roots too, even when
                // none of their entries need to be changed for this release.
                if (pair.Value.Count < 2) continue;
                string guid = AssetDatabase.AssetPathToGUID(pair.Key);
                if (settings.FindAssetEntry(guid, true) != null || retained.Any(i => i._Guid == guid) ||
                    pair.Key.Contains("/Resources/")) continue;
                var shared = new Entry(guid, Array.Empty<AssetItem>(), AssetItem.AddressableFolder + "SharedTexture-" + guid);
                foreach (var user in pair.Value) shared.dependents.Add(AssetDatabase.AssetPathToGUID(user));
                entries.Add(pair.Key, shared);
            }
        }

        static bool IsWardrobeMaterial(UMAMaterial material, string path) =>
            material.materialType == UMAMaterial.MaterialType.UseExistingMaterial &&
            (path.StartsWith("Assets/AnimeFemale/", StringComparison.Ordinal) ||
             path.StartsWith("Assets/ImportedWardrobe/", StringComparison.Ordinal));

        internal void Apply(AddressableAssetSettings settings)
        {
            foreach (var pair in overlayMaterials)
            {
                var overlay = AssetDatabase.LoadAssetAtPath<OverlayDataAsset>(pair.Key);
                // Play Mode caches the effective name here. Pack the same name even
                // after a cold start, preserving any explicit UMA alias.
                overlay._oldOverlayName = overlay.overlayName;
                overlay.materialName = pair.Value.name;
                overlay.material = pair.Value.reference;
                // Always serialize the staged overlay, including name-only assets
                // whose dependency cache can still contain a resolved material.
                EditorUtility.SetDirty(overlay);
            }
            var registered = settings.GetLabels().ToHashSet();
            foreach (var asset in entries.Values)
            {
                var entry = settings.CreateOrMoveEntry(asset.guid, group, false, false);
                entry.SetAddress(asset.address, false);
                foreach (var label in asset.labels) entry.SetLabel(label, true, registered.Add(label), false);
                // The same path can have several serialized records. Any one can pin the texture chain.
                foreach (var item in asset.items)
                {
                    item.IsAddressable = true;
                    item.AddressableGroup = group.Name;
                    item.AddressableAddress = entry.address;
                    item.AddressableLabels = string.Join(";", asset.labels) + ";";
                    item.FreeReference();
                }
            }
            var missing = registered.Except(settings.GetLabels()).FirstOrDefault();
            if (missing != null) throw new BuildFailedException($"Could not register wardrobe label '{missing}'.");
        }

        internal void ValidateResources(string[] roots)
        {
            if (!HasEntries) return;
            string leak = AssetDatabase.GetDependencies(roots, true).FirstOrDefault(p =>
                entries.TryGetValue(p, out var entry) && entry.items.Length != 0);
            if (leak == null) return;
            string source = roots.First(p => AssetDatabase.GetDependencies(p, true).Contains(leak));
            throw new BuildFailedException($"Addressable wardrobe asset '{leak}' is still referenced by Resources asset '{source}'.");
        }
    }
}
