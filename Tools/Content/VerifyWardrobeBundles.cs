// Run in Edit Mode after a packed wardrobe build. See ArtSource/UMA/WardrobePipeline.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UnityEditor;
using UnityEditor.AddressableAssets.Build.Layout;
using UnityEngine;

public static class VerifyWardrobeBundles
{
    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
        var path = Directory.GetFiles("Library/com.unity.addressables/BuildReports", "buildlayout_*.json")
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (path == null) throw new InvalidDataException("Build the packed wardrobe with build reporting enabled.");
        var report = BuildLayout.Open(path, readFullFile: true);
        var loaded = new Dictionary<BuildLayout.Bundle, AssetBundle>();
        AssetBundle Load(BuildLayout.Bundle bundle)
        {
            if (loaded.TryGetValue(bundle, out var result)) return result;
            result = AssetBundle.LoadFromFile(Path.Combine(report.LocalCatalogBuildPath, bundle.Name));
            if (!result) throw new InvalidDataException("Could not load " + bundle.Name);
            loaded.Add(bundle, result);
            return result;
        }

        try
        {
            if (report.BuildScript != "Wardrobe release (packed)" || !string.IsNullOrEmpty(report.BuildError))
                throw new InvalidDataException("The latest report must be a successful packed wardrobe build.");
            var group = report.Groups.Single(g => g.Name == "UMA_SharedItems");
            var textures = group.Bundles.SelectMany(b => b.Files).SelectMany(f => f.OtherAssets)
                .GroupBy(a => a.AssetPath).Where(g => g.Count() > 1 &&
                    AssetDatabase.GetMainAssetTypeAtPath(g.Key) == typeof(Texture2D)).Select(g => g.Key).ToArray();
            if (textures.Length != 0)
                throw new InvalidDataException("Repeated wardrobe textures: " + string.Join(", ", textures));

            // Exercise the serialized objects, not overlays already resolved by the Editor.
            var overlays = group.Bundles.SelectMany(b => b.Files).SelectMany(f => f.Assets)
                .Where(a => a.AddressableName.StartsWith("UMA/OverlayDataAsset-") &&
                    !a.ExternallyReferencedAssets.Any(e => e.AddressableName.StartsWith("UMA/UMAMaterial-"))).ToArray();
            var materials = new HashSet<UMAMaterial>();
            var shared = new HashSet<Texture2D>();
            int references = 0;
            foreach (var asset in overlays)
            {
                foreach (var dependency in asset.Bundle.ExpandedDependencies) Load(dependency);
                foreach (var dependency in asset.Bundle.Dependencies) Load(dependency);
                var overlay = Load(asset.Bundle).LoadAsset<OverlayDataAsset>(asset.InternalId);
                if (!overlay) throw new InvalidDataException("Could not load " + asset.AssetPath);
                if (overlay.material || string.IsNullOrEmpty(overlay.materialName))
                    throw new InvalidDataException("Expected a local material name on " + asset.AssetPath);
                var material = overlay.GetMaterial();
                if (!material || material.name != overlay.materialName || !material.material || !material.material.shader)
                    throw new InvalidDataException("Unresolved material on " + asset.AssetPath);
                materials.Add(material);
                foreach (var dep in asset.ExternallyReferencedAssets.Where(e => e.AddressableName.StartsWith("UMA/SharedTexture-")))
                {
                    var texture = Load(dep.Bundle).LoadAsset<Texture2D>(dep.InternalId);
                    if (!texture || (!overlay.textureList.Contains(texture) && overlay.alphaMask != texture))
                        throw new InvalidDataException($"Missing shared texture {dep.AssetPath} on {asset.AssetPath}");
                    shared.Add(texture);
                    references++;
                }
            }
            if (references <= shared.Count) throw new InvalidDataException("No shared overlay textures were exercised.");
            return $"Verified {overlays.Length} overlays, {materials.Count} local materials and {references} references to {shared.Count} shared textures.";
        }
        finally
        {
            foreach (var bundle in loaded.Values.Reverse()) bundle.Unload(true);
            report.Close();
        }
    }
}
