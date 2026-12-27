using System;
using System.Collections.Generic;
using System.Linq;
using IndexedCharacters;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.UIElements;
using static Campaign3.CampaignText;

namespace Campaign3
{
#if UNITY_EDITOR
    internal sealed class CampaignAppearanceBuild : UnityEditor.Build.IProcessSceneWithReport
    {
        public int callbackOrder => 0;
        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, UnityEditor.Build.Reporting.BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var campaign in root.GetComponentsInChildren<NationalCampaign>(true))
                    campaign.BakeAppearanceTags();
        }
    }
#endif

    public static class CampaignAppearanceSettings
    {
        const string RaceKey = "Campaign3.Appearance.Races";
        const string IncludeKey = "Campaign3.Appearance.IncludeNonHistorically";
        static readonly string[] Races = { "Human Male 3.0", "Human Female 3.0", "Anime Female" };
        static readonly string[] RaceLabels = { "Human Male", "Human Female", "Anime Female" };
        const int DefaultRaceMask = 1 << 0; // Human Male
        static int AllRaces => (1 << Races.Length) - 1;
        static int RaceMask
        {
            get
            {
                int mask = PlayerPrefs.GetInt(RaceKey, DefaultRaceMask) & AllRaces;
                return mask == 0 ? DefaultRaceMask : mask;
            }
        }
        static bool IncludeNonHistorical => PlayerPrefs.GetInt(IncludeKey, 0) == 1;

        internal static Func<int, HistoricalAppearance.Context, string> CreateGenerator(UMA.UMARandomizer[] profiles, IEnumerable<string> nonHistorical)
        {
            var excluded = CorrectedAppearance.NonHistoricalExclusions(nonHistorical);
            var all = CorrectedAppearance.CreateGenerator(profiles);
            var historical = new HistoricalAppearance(profiles, excluded);
            int lastMask = 0;
            string[] choices = Races;
            return (seed, context) =>
            {
                // Settings can change after the campaign has already generated its initial roster.
                int mask = RaceMask;
                if (lastMask != mask)
                {
                    choices = Races.Where((_, i) => (mask & (1 << i)) != 0).ToArray();
                    lastMask = mask;
                }
                string race = choices[seed % choices.Length];
                return IncludeNonHistorical ? all(race, seed) : historical.Generate(race, seed, context);
            };
        }

        public static VisualElement CreateField(params VisualElement[] raceExamples)
        {
            var box = new VisualElement { name = "campaignAppearance" };
            var title = new Label();
            title.AddToClassList("section-title");
            box.Add(title);
            var races = new Toggle[Races.Length];
            var include = new Toggle { name = "includeNonHistorically", value = IncludeNonHistorical };
            void SyncRaces()
            {
                int mask = RaceMask;
                for (int i = 0; i < races.Length; i++)
                {
                    races[i].SetValueWithoutNotify((mask & (1 << i)) != 0);
                    races[i].SetEnabled(mask != (1 << i));
                    if (i < raceExamples.Length)
                        raceExamples[i].style.display = races[i].value ? DisplayStyle.Flex : DisplayStyle.None;
                }
            }
            for (int i = 0; i < races.Length; i++)
            {
                int bit = 1 << i;
                var toggle = new Toggle { name = "race" + RaceLabels[i].Replace(" ", "") };
                races[i] = toggle;
                box.Add(toggle);
                toggle.RegisterValueChangedCallback(e =>
                {
                    int mask = e.newValue ? RaceMask | bit : RaceMask & ~bit;
                    if (mask != 0)
                    {
                        PlayerPrefs.SetInt(RaceKey, mask);
                        PlayerPrefs.Save();
                    }
                    SyncRaces();
                });
            }
            SyncRaces();
            box.Add(include);
            include.RegisterValueChangedCallback(e =>
            {
                PlayerPrefs.SetInt(IncludeKey, e.newValue ? 1 : 0);
                PlayerPrefs.Save();
            });
            void Localize()
            {
                title.text = L("Random 3D appearances");
                for (int i = 0; i < races.Length; i++) races[i].text = L(RaceLabels[i]);
                include.text = L("Include Non-historically");
                include.tooltip = L("Allow non-historical outfits, hairstyles and colors for newly generated officers.");
            }
            box.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                Localize();
                NavalText.Instance.LanguageChanged += Localize;
            });
            box.RegisterCallback<DetachFromPanelEvent>(_ => NavalText.Instance.LanguageChanged -= Localize);
            return box;
        }
    }
}
