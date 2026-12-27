using UnityEngine;
#if UNITY_EDITOR
using System;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine.UIElements;
#endif

namespace IndexedCharacters
{
    public sealed partial class IndexCharacterCreator
    {
#if UNITY_EDITOR
        Toggle metadataMode;
        bool EditingMetadata => metadataMode?.value == true;
        internal const string CustomTagPrefix = "wardrobe:";
        const string NonCommercialLabel = "non-commercial";
        const string DeprecatedLabel = "deprecated";

        static void UpdateMetadataBadges(Button button, UnityEngine.Object asset)
        {
            if (!AssetDatabase.Contains(asset)) return;
            var labels = AssetDatabase.GetLabels(asset);
            bool nc = labels.Contains(NonCommercialLabel);
            bool deprecated = labels.Contains(DeprecatedLabel);
            bool nh = labels.Contains(CorrectedAppearance.NonHistoricalLabel);
            button.Q(className: "metadata-badges")?.RemoveFromHierarchy();
            bool marked = nc || deprecated || nh;
            button.EnableInClassList("metadata-text-only", marked && button.Q<Image>() == null);
            if (!marked) return;

            var badges = new VisualElement { pickingMode = PickingMode.Ignore };
            badges.AddToClassList("metadata-badges");
            void AddBadge(string text, string style)
            {
                var badge = new Label(text) { pickingMode = PickingMode.Ignore };
                badge.AddToClassList(style);
                badges.Add(badge);
            }
            if (nc) AddBadge("NC", NonCommercialLabel);
            if (deprecated) AddBadge("DE", DeprecatedLabel);
            if (nh) AddBadge("NH", CorrectedAppearance.NonHistoricalLabel);
            button.Add(badges);
        }

        void InspectAsset(UnityEngine.Object asset, Button button)
        {
            if (editorDialog != null) return;
            string path = AssetDatabase.GetAssetPath(asset);
            if (string.IsNullOrEmpty(path))
            {
                SetStatus("ModMetadata");
                return;
            }
            var labels = AssetDatabase.GetLabels(asset);
            var box = OpenDialog("metadataDialog", asset.name);
            string info = asset is UMAWardrobeRecipe recipe
                ? recipe.wardrobeSlot + "  ·  " + string.Join(", ", recipe.compatibleRaces) : T("Preset");
            box.Add(new Label(info + "\n" + path) { name = "assetMetadata" });
            var nc = new Toggle(T("NonCommercial")) { name = "nonCommercial", value = labels.Contains(NonCommercialLabel) };
            var old = new Toggle(T("Deprecated")) { name = "deprecated", value = labels.Contains(DeprecatedLabel) };
            var nh = new Toggle(T("NonHistorically")) { name = "nonHistorically", value = labels.Contains(CorrectedAppearance.NonHistoricalLabel) };
            box.Add(nc);
            box.Add(old);
            box.Add(nh);
            var policy = new Label();
            box.Add(policy);
            void Describe() => policy.text = old.value ? T("EditorOnly") :
                nc.value ? T("OpenOnly") : T("BothReleases");
            nc.RegisterValueChangedCallback(_ => Describe());
            old.RegisterValueChangedCallback(_ => Describe());
            Describe();
            var tags = new TextField(T("OtherTags")) { name = "tags",
                value = string.Join(", ", labels.Where(l => l.StartsWith(CustomTagPrefix, StringComparison.Ordinal)).Select(l => l.Substring(CustomTagPrefix.Length))),
                tooltip = T("TagHint") };
            box.Add(tags);
            var actions = new VisualElement();
            actions.AddToClassList("row");
            box.Add(actions);
            actions.Add(new Button(CloseDialog) { text = T("Cancel") });
            actions.Add(new Button(() => Run(() => {
                var edited = AssetDatabase.GetLabels(asset).Where(l => l != DeprecatedLabel && l != NonCommercialLabel && l != CorrectedAppearance.NonHistoricalLabel &&
                    !l.StartsWith(CustomTagPrefix, StringComparison.Ordinal)).ToList();
                if (nc.value) edited.Add(NonCommercialLabel);
                if (old.value) edited.Add(DeprecatedLabel);
                if (nh.value) edited.Add(CorrectedAppearance.NonHistoricalLabel);
                edited.AddRange(tags.value.Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).Select(t => CustomTagPrefix + t));
                AssetDatabase.SetLabels(asset, edited.Distinct(StringComparer.Ordinal).ToArray());
                historicalGenerator = null;
                UpdateMetadataBadges(button, asset);
                CloseDialog();
                SetStatus("MetadataSaved", asset.name);
            })) { text = T("SaveTags"), name = "saveTags" });
            nc.Focus();
        }
#else
        bool EditingMetadata => false;
#endif
    }
}
