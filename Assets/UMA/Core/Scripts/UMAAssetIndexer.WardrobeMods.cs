using System;
using System.Collections.Generic;
using System.Linq;
using UMA.CharacterSystem;
using UnityEngine;

namespace UMA
{
    public partial class UMAAssetIndexer
    {
        // Session-only lookups. Never put installed content into the serialized authoring index.
        readonly HashSet<(Type, string)> runtimeWardrobeKeys = new();

        public void HideRuntimeWardrobeAssets(HashSet<string> excluded)
        {
            foreach (var table in TypeLookup)
                foreach (var pair in table.Value.Where(p => excluded.Contains(p.Value._Guid)).ToList())
                {
                    table.Value.Remove(pair.Key);
                    runtimeWardrobeKeys.Add((table.Key, pair.Key));
                }
        }

        public void RegisterRuntimeWardrobeAsset(string guid, UnityEngine.Object asset)
        {
            var type = asset.GetType();
            string name = AssetItem.GetEvilName(asset);
            var item = new AssetItem(type, asset) { _Guid = guid, IsAlwaysLoaded = true };
            GetAssetDictionary(type).Add(name, item);
            runtimeWardrobeKeys.Add((type, name));
        }

        public static UMATextRecipe ResolveRuntimeWardrobe(UMATextRecipe recipe)
        {
            if (!recipe || !theIndexer || !theIndexer.runtimeWardrobeKeys.Contains((recipe.GetType(), AssetItem.GetEvilName(recipe)))) return recipe;
            var table = theIndexer.GetAssetDictionary(recipe.GetType());
            return table.TryGetValue(AssetItem.GetEvilName(recipe), out var item) ? item.Item as UMATextRecipe : null;
        }

        public void FinishRuntimeWardrobeAsset(UnityEngine.Object asset)
        {
#if UMA_ADDRESSABLES
            if (asset is OverlayDataAsset overlay && !overlay.material && !string.IsNullOrEmpty(overlay.materialName))
                overlay.material = GetAsset<UMAMaterial>(overlay.materialName);
            PostProcessItem(asset);
#endif
        }

        public void ResetRuntimeWardrobe()
        {
            if (runtimeWardrobeKeys.Count == 0) return;
            runtimeWardrobeKeys.Clear();
            DoInitialDictionaryLoad();
            RebuildRaceRecipes();
        }
    }
}
