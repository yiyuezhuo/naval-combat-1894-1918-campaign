using static Campaign3.CampaignText;
using System;
using System.IO;
using System.Linq;
using CoreUtils;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        [SerializeField] Texture2D officerModelExample, edwardianModelExample, admiralModelExample;

        Label cashValue, manpowerValue, prestigeValue, fleetStrength, constructionStrength, toastMessage;
        VisualElement campaignMenu;
        bool resumeAfterMenu;
        IVisualElementScheduledItem hideToast;

        Label ResourceValue(VisualElement host, string title, string iconPath)
        {
            var cell = Row(host);
            cell.AddToClassList("national-resource");
            cell.tooltip = title;
            cell.Add(new Image
            {
                vectorImage = Resources.Load<VectorImage>(iconPath),
                pickingMode = PickingMode.Ignore
            });
            icons.AttachTooltip(cell);
            return Text(cell, "", "resource-value");
        }

        void Toast(string message)
        {
            if (toastMessage == null)
            {
                var area = new VisualElement { pickingMode = PickingMode.Ignore };
                area.AddToClassList("campaign-toast-area");
                root.Add(area);
                toastMessage = Text(area, "", "campaign-toast");
                toastMessage.pickingMode = PickingMode.Ignore;
                hideToast = toastMessage.schedule.Execute(() => area.style.display = DisplayStyle.None);
            }
            toastMessage.text = message;
            toastMessage.parent.style.display = DisplayStyle.Flex;
            toastMessage.parent.BringToFront();
            hideToast.ExecuteLater(3500);
        }

        void OpenCampaignMenu()
        {
            resumeAfterMenu = running;
            var panel = OpenDialog(L("Campaign menu"));
            panel.AddToClassList("campaign-menu");
            campaignMenu = modal;
            var save = Button(panel, L("Save campaign"), () =>
            {
                try
                {
                    world.Save();
                    panel.Q<Button>("loadCampaign").SetEnabled(true);
                    Toast(L("Campaign saved."));
                }
                catch (Exception ex) { Debug.LogException(ex); Toast(L("Could not save campaign: ") + ex.Message); }
            });
            save.name = "saveCampaign";
            var load = Button(panel, L("Load campaign"), Load);
            load.name = "loadCampaign";
            load.SetEnabled(File.Exists(NationalState.SavePath));
            Button(panel, L("Settings"), OpenCampaignSettings);
            Button(panel, L("Return to game"), CloseDialog);
            Button(panel, L("Return to campaign start"), () =>
            {
                var confirm = OpenDialog(L("Return to campaign start?"), nested: true);
                Text(confirm, L("Progress since your last save will be lost."));
                Button(confirm, L("Stay in campaign"), CloseDialog);
                Button(confirm, L("Return to start"), () =>
                    UnityEngine.SceneManagement.SceneManager.LoadScene("CampaignPrototype3")).name = "confirmCampaignStart";
            }).name = "returnToCampaignStart";
            Button(panel, MenuNavigation.ReturnLabel, () =>
            {
                var confirm = OpenDialog(MenuNavigation.ReturnLabel + "?", nested: true);
                confirm.AddToClassList("campaign-menu");
                Text(confirm, L("Progress since your last save will be lost."));
                Button(confirm, L("Stay in campaign"), CloseDialog);
                Button(confirm, MenuNavigation.ReturnLabel, MenuNavigation.Return).name = "confirmMainMenu";
            }).name = "campaignMainMenu";
        }

        void OpenCampaignSettings()
        {
            var panel = OpenDialog(L("Settings"), nested: true);
            panel.AddToClassList("campaign-settings");
            var settings = new ScrollView();
            panel.Add(settings);
            var language = new DropdownField(NavalText.Instance.Text("Ui.Main.Language"), NavalText.LanguageNames.ToList(),
                Array.IndexOf(NavalText.Cultures, NavalText.Instance.Culture)) { name = "settingsLanguage" };
            settings.Add(language);
            language.RegisterValueChangedCallback(_ => ChangeCampaignLanguage(NavalText.Cultures[language.index]));
            var enabled = new Toggle(L("Music")) { name = "campaignMusicEnabled", value = GameMusic.Strategy.Enabled };
            enabled.RegisterValueChangedCallback(e => GameMusic.Strategy.Enabled = e.newValue);
            settings.Add(enabled);
            var music = new Slider(L("Music volume"), 0, 1) { name = "campaignMusicVolume", value = GameMusic.Strategy.Volume };
            music.RegisterValueChangedCallback(e => GameMusic.Strategy.Volume = e.newValue);
            settings.Add(music);
            var effects = new Slider(L("Effects volume"), 0, 1) { name = "campaignEffectsVolume", value = sound.EffectsVolume };
            effects.RegisterValueChangedCallback(e => sound.EffectsVolume = e.newValue);
            settings.Add(effects);
            Button(settings, L("Next track"), GameMusic.Strategy.Skip).name = "campaignNextTrack";
            settings.Add(RightDragPreference.CreateField());
            settings.Add(NavalPaintPreferences.CreateField());
            settings.Add(NightLightingPreference.CreateField());
            var rules = NavalGame.LeaderRulesField(L("Naval leader rules"), NavalGame.PreferredLeaderRules(true));
            settings.Add(rules);
            var immobileShips = NavalGame.ImmobileShipRuleField(NavalGame.PreferredImmobileShipRule(true));
            settings.Add(immobileShips);
            icons.AttachTooltip(immobileShips);
            var structuralDamage = NavalGame.StructuralDamageRuleField(NavalGame.StructuralDamageSinking);
            settings.Add(structuralDamage);
            structuralDamage.RegisterValueChangedCallback(e => NavalGame.StructuralDamageSinking = e.newValue);
            immobileShips.RegisterValueChangedCallback(e => NavalGame.SetPreferredImmobileShipRule(true, e.newValue));
            rules.RegisterValueChangedCallback(_ => NavalGame.SetPreferredLeaderRules(true, (NavalCombatCore.LeaderRuleMode)rules.index));
            AggressionControl(settings, world.Aggression, value => world.Aggression = value);
            PortraitOptions(settings, includePipeline: true);
            settings.Add(RuntimeErrors.LogFolderButton());
            Button(panel, L("Back"), CloseDialog);
        }

        void ChangeCampaignLanguage(string culture)
        {
            NavalText.Instance.SetLanguage(culture);
            ApplyLanguageFont();
            CloseDialog();
            CloseDialog();
            clock.RemoveFromHierarchy();
            root.Q(className: "campaign-sidebar").RemoveFromHierarchy();
            tools.RemoveFromHierarchy();
            alerts.RemoveFromHierarchy();
            BuildCampaignControls();
            locationCommands = null;
            atlas.Refresh();
            Refresh();
            OpenCampaignMenu();
            OpenCampaignSettings();
        }

        void ResetPortraitBindings()
        {
            loadedPortraits.Clear();
            photos.Clear();
            deck.Clear();
            cards.Clear();
            locationCommands?.Clear();
            portCards.Clear();
        }

        RadioButtonGroup PortraitOptions(VisualElement host, bool includePipeline = false)
        {
            Text(host, L("Officer portraits"), "section-title");
            var modes = new[] {
                NavalPortraitMode.PreferPhoto, NavalPortraitMode.PreferModel,
                NavalPortraitMode.Photo, NavalPortraitMode.Model
            };
            var group = new RadioButtonGroup(null, new() {
                L("Prefer 2D"), L("Prefer 3D"), L("2D only"), L("3D only")
            }) { name = "portraitPreference" };
            group.Query<RadioButton>().First().parent.AddToClassList("portrait-options");
            void SyncMode() => group.SetValueWithoutNotify(Array.IndexOf(modes, PortraitPreferences.Mode));
            group.RegisterCallback<AttachToPanelEvent>(_ =>
            {
                SyncMode();
                PortraitPreferences.Changed += SyncMode;
            });
            group.RegisterCallback<DetachFromPanelEvent>(_ => PortraitPreferences.Changed -= SyncMode);
            group.RegisterValueChangedCallback(e =>
            {
                if ((uint)e.newValue < modes.Length) PortraitPreferences.Mode = modes[e.newValue];
            });
            host.Add(group);

            var row = Row(host);
            VisualElement Examples(NavalPortraitMode choice)
            {
                var strip = Row(row);
                strip.AddToClassList("portrait-examples");
                strip.AddManipulator(new Clickable(() => group.value = Array.IndexOf(modes, choice)));
                return strip;
            }
            var photos = Examples(NavalPortraitMode.PreferPhoto);
            AddPhotoExample(photos, "Tōgō Heihachirō");
            AddPhotoExample(photos, "John Jellicoe");
            var models = Examples(NavalPortraitMode.PreferModel);
            var dewey = Example(models, L("George Dewey"));
            dewey.style.backgroundImage = officerModelExample;
            var edwardian = Example(models, L("Edwardian Blouse and Skirt 1900s"));
            edwardian.AddToClassList("edwardian-example");
            edwardian.style.backgroundImage = edwardianModelExample;
            var admiral = Example(models, L("Japanese Admiral A"));
            admiral.AddToClassList("admiral-example");
            admiral.style.backgroundImage = admiralModelExample;
            if (includePipeline) RuntimePipelineSettings.AddTo(host);
            host.Add(CampaignAppearanceSettings.CreateField(dewey, edwardian, admiral));
            return group;
        }

        Toggle OfficerPoolOptions(Foldout host, OfficerPoolFilter filter, Button generate)
        {
            void RefreshCount()
            {
                int count = catalog.People.Count(filter.Includes);
                host.text = F($"Historical officer pool · {count} of {catalog.People.Count}");
                generate.SetEnabled(count > 0);
            }

            Toggle Option(string label, Action<bool> change, bool selected = true)
            {
                var toggle = new Toggle(label) { value = selected };
                host.Add(toggle);
                toggle.RegisterValueChangedCallback(evt => { change(evt.newValue); RefreshCount(); });
                return toggle;
            }

            Text(host, L("Collection"), "section-title");
            foreach (var batch in filter.Batches.ToArray())
            {
                string label = batch switch
                {
                    "base" => L("Base collection"),
                    "royal-navy-1894-1918" => L("Royal Navy (1894–1918)"),
                    "meiji-japan" => L("Meiji Japan · Statesmen and officers"),
                    "" => L("Unspecified collection"),
                    _ => batch,
                };
                Option(label, on => { if (on) filter.Batches.Add(batch); else filter.Batches.Remove(batch); });
            }
            Text(host, L("Historical background"), "section-title");
            foreach (var background in filter.Backgrounds.ToArray())
                Option(L(background.ToString()), on =>
                {
                    if (on) filter.Backgrounds.Add(background); else filter.Backgrounds.Remove(background);
                });
            Option(L("Unclassified"), on => filter.IncludeUnclassified = on);
            Text(host, L("Portrait"), "section-title");
            var requirePhoto = Option(L("Require a 2D portrait"), on => filter.RequirePhoto = on, filter.RequirePhoto);
            requirePhoto.name = "requirePortrait";
            RefreshCount();
            return requirePhoto;
        }

        static VisualElement Example(VisualElement pair, string name)
        {
            var image = new VisualElement { tooltip = name };
            image.AddToClassList("portrait-example");
            pair.Add(image);
            return image;
        }

        void AddPhotoExample(VisualElement pair, string name)
        {
            var image = Example(pair, name);
            var leader = catalog.People.First(o => o.name.english == name);
            image.tooltip = leader.name.GetShortName();
            var photo = portraits.Get(leader.portraitReference);
            var poll = image.schedule.Execute(() => image.style.backgroundImage = photo.Texture);
            poll.Every(100).Until(() => photo.Finished && image.style.backgroundImage.value.texture == photo.Texture);
        }
    }
}
