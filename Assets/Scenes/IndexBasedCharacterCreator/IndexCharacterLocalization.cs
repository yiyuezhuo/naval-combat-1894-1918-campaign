using System;
using System.Collections.Generic;
using System.Linq;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndexedCharacters
{
    public sealed partial class IndexCharacterCreator
    {
        string statusKey;
        object[] statusArgs;

        internal static string T(string key, params object[] args) =>
            NavalText.Instance.Text("Ui.Creator." + key, args);

        static string OptionName(string id) => OptionName(id, id);

        static string OptionName(string id, string fallback)
        {
            var key = "Ui.Creator.Option." + id;
            var value = NavalText.Instance.Text(key);
            return value == key ? fallback : value;
        }

        static List<string> CameraModes() => new() { T("AutoFit"), T("FixedScale") };
        static List<string> LibraryNames()
        {
            var names = new List<string> { T("Library1"), T("Library2"), T("UMAOriginals"), "Mixamo" };
            if (CharacterAnimations.CharacterClipSettings.Load().Custom?.Clips is { Length: > 0 })
                names.Add(T("Custom"));
            return names;
        }

        void SetupLanguage()
        {
            var language = root.Q<DropdownField>("creatorLanguage");
            language.choices = NavalText.LanguageNames.ToList();
            language.RegisterValueChangedCallback(e =>
            {
                if (e.target == language && language.index >= 0) NavalText.Instance.SetLanguage(NavalText.Cultures[language.index]);
            });
            NavalText.Instance.LanguageChanged += Localize;
            Localize();
        }

        void Localize()
        {
            var text = NavalText.Instance;
            var suffix = text.Culture switch { "ja-JP" => "JP", "zh-CN" => "SC", "zh-TW" => "TC", _ => "" };
            var font = suffix.Length == 0 && interfaceFont != null ? interfaceFont
                : Resources.Load<Font>("Naval/Fonts/NotoSans" + suffix + "-Regular");
            if (font != null) root.style.unityFontDefinition = FontDefinition.FromFont(font);
            var language = root.Q<DropdownField>("creatorLanguage");
            language.tooltip = text.Text("Ui.Main.Language");
            language.SetValueWithoutNotify(language.choices[Array.IndexOf(NavalText.Cultures, text.Culture)]);
            root.Q<Label>("title").text = request == null ? T("Title") : T("EditTitle", request.name);
            foreach (var (id, key) in new[] {
                ("import","Paste"), ("copy","Copy"), ("load","LoadMenu"), ("save","SaveMenu"), ("mods","Mods"),
                ("apply","Return"), ("cancel","Cancel"), ("frame","Frame"), ("resetView","ResetView"), ("replay","Replay") })
                root.Q<Button>(id).text = T(key);
            foreach (var tab in root.Q("tabs").Children().OfType<Button>()) tab.text = T(tab.name);
            race.label = T("Race");
            fullModels.text = T("FullModels");
            fullModels.tooltip = T("FullModelsHint");
            var camera = root.Q<DropdownField>("cameraMode");
            camera.label = T("Camera");
            camera.tooltip = T("CameraHint");
            RelabelChoices(camera, CameraModes());
            LocalizeBackground();
            var animations = root.Q<DropdownField>("animationLibrary");
            animations.tooltip = T("Library");
            RelabelChoices(animations, LibraryNames());
            root.Q<DropdownField>("animationClip").label = T("Motion");
            root.Q<Label>("viewHint").text = T("ViewHint");
#if UNITY_EDITOR
            metadataMode.label = T("Metadata");
            metadataMode.tooltip = T("MetadataHint");
#endif
            if (statusKey != null) status.text = T(statusKey, statusArgs);
            if (ready && !needsRefresh) Refresh();
        }

        static void RelabelChoices(DropdownField field, List<string> names)
        {
            int index = field.index;
            field.choices = names;
            field.SetValueWithoutNotify(names[Math.Max(0, index)]);
        }

        void SetStatus(string key, params object[] args)
        {
            statusKey = key;
            statusArgs = args;
            status.text = key == null ? "" : T(key, args);
        }

        void OnDestroy()
        {
            NavalText.Instance.LanguageChanged -= Localize;
            foreach (var preset in filePresets) if (preset) Destroy(preset);
            ReleaseStage();
        }
    }
}
