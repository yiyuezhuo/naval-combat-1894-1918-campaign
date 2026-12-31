using System;
using Campaign3;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public sealed class NavalMainMenu : MonoBehaviour
{
    static readonly string[] Fonts = { "", "JP", "SC", "TC" };
    VisualElement cover, commands, backdrop;
    Font titleFont;

    void Start()
    {
        GameMusic.EnterStrategy();
        NavalHostServices.InitializeLanguage();
        cover = GetComponent<UIDocument>().rootVisualElement.Q("cover");
        GameUiTheme.AttachDropdowns(cover);
        commands = cover.Q("commands");
        backdrop = cover.Q("settingsBackdrop");
        cover.Q("shade").generateVisualContent += DrawShade;
        cover.RegisterCallback<GeometryChangedEvent>(e =>
        {
            float scale = Mathf.Min(1, e.newRect.height / 700, e.newRect.width / 980);
            commands.style.scale = new Scale(new Vector2(scale, scale));
        });
        titleFont = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Times New Roman", "Liberation Serif" }, 62);
        if (titleFont) cover.Q("title").style.unityFontDefinition = FontDefinition.FromFont(titleFont);
        cover.Q<Label>("credits").text = $"v{Application.version}   ·   by January Desk";
        void Bind(string id, Action action) => cover.Q<Button>(id).clicked += action;
        Bind("Tutorial", () => MenuNavigation.Open(MenuNavigation.Scenarios, scenario: NavalGame.TutorialScenario));
        Bind("Scenarios", () => MenuNavigation.Open(MenuNavigation.Scenarios));
        Bind("CampaignTutorial", () => MenuNavigation.Open(MenuNavigation.Campaign, scenario: NationalCampaign.TutorialScenario));
        Bind("New", () => MenuNavigation.Open(MenuNavigation.Campaign));
        Bind("Continue", () => MenuNavigation.Open(MenuNavigation.Campaign, resume: true));
        cover.Q<Button>("Continue").SetEnabled(NationalCampaign.HasSave);
        Bind("Editor", () => MenuNavigation.Open(MenuNavigation.Shipyard));
        Bind("Settings", () => ShowSettings(true));
        Bind("Done", () => ShowSettings(false));
        Bind("Exit", Exit);
        Bind("GitHub", () => Application.OpenURL("https://github.com/yiyuezhuo/naval-combat-1894-1918-campaign"));
        Bind("Discord", () => Application.OpenURL("https://discord.gg/7ucGnrBFwz"));
        backdrop.RegisterCallback<PointerDownEvent>(e => { if (e.target == backdrop) ShowSettings(false); });
        for (int i = 0; i < NavalText.LanguageNames.Length; i++)
        {
            string culture = NavalText.Cultures[i];
            var button = new Button(() =>
            {
                NavalText.Instance.SetLanguage(culture);
                Localize();
            }) { name = culture, text = NavalText.LanguageNames[i] };
            SetFont(button, i);
            cover.Q("languages").Add(button);
        }
        var settings = cover.Q<ScrollView>("settingsFields");
        void MusicRow(string name, GameMusic.Channel channel)
        {
            var row = new VisualElement();
            row.AddToClassList("music-row");
            var enable = new Toggle { name = name, value = channel.Enabled };
            var volume = new Slider(0, 1) { name = name + "Volume", value = channel.Volume };
            enable.RegisterValueChangedCallback(e => channel.Enabled = e.newValue);
            volume.RegisterValueChangedCallback(e => channel.Volume = e.newValue);
            row.Add(enable);
            row.Add(volume);
            settings.Add(row);
        }
        MusicRow("CampaignMusic", GameMusic.Strategy);
        MusicRow("BattleMusic", GameMusic.Tactical);
        settings.Add(RightDragPreference.CreateField());
        settings.Add(new Label { name = "portraitTitle" });
        settings.Add(NavalPortraitPreferences.Campaign.CreateField("campaignPortraitPreference", "Campaign"));
        settings.Add(NavalPortraitPreferences.Scenario.CreateField("scenarioPortraitPreference", "Scenario"));
        settings.Add(NavalPaintPreferences.CreateField());
        settings.Add(NightLightingPreference.CreateField());
        settings.Add(CampaignAppearanceSettings.CreateField());
        cover.Q("settingsActions").Insert(0, RuntimeErrors.LogFolderButton());
        Localize();
    }

    static void SetFont(VisualElement element, int index)
    {
        var font = Resources.Load<Font>("Naval/Fonts/NotoSans" + Fonts[index] + "-Regular");
        if (font) element.style.unityFontDefinition = FontDefinition.FromFont(font);
    }

    void Localize()
    {
        var strings = NavalText.Instance;
        string Text(string key) => strings.Text("Ui.Main." + key);
        SetFont(cover, Array.IndexOf(NavalText.Cultures, strings.Culture));
        commands.Q<Label>("Tutorials").text = Text("Tutorials");
        foreach (var b in commands.Query<Button>().ToList())
            if (!b.ClassListContains("external-link")) b.text = Text(b.name);
        cover.Q<Label>("settingsTitle").text = Text("Settings");
        cover.Q<Label>("languageTitle").text = Text("Language");
        foreach (string name in new[] { "CampaignMusic", "BattleMusic" })
            cover.Q<Toggle>(name).text = cover.Q<Slider>(name + "Volume").tooltip = Text(name);
        cover.Q<Label>("portraitTitle").text = strings.Text("Ui.Portrait.Source");
        cover.Q<Button>("Done").text = Text("Done");
        cover.Q<Button>("openLogFolder").text = strings.Text("Ui.Errors.OpenFolder");
        foreach (var b in cover.Q("languages").Query<Button>().ToList())
            b.EnableInClassList("chosen", b.name == strings.Culture);
    }

    void ShowSettings(bool show)
    {
        commands.SetEnabled(!show);
        backdrop.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        cover.Q<Button>(show ? NavalText.Instance.Culture : "Settings").Focus();
    }

    void Update()
    {
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true && !commands.enabledSelf)
            ShowSettings(false);
    }

    static void DrawShade(MeshGenerationContext ctx)
    {
        var size = ctx.visualElement.contentRect.size;
        var mesh = ctx.Allocate(8, 18);
        void Stop(float fraction, byte alpha)
        {
            var tint = new Color32(9, 24, 38, alpha);
            mesh.SetNextVertex(new Vertex { position = new Vector3(fraction * size.x, 0, Vertex.nearZ), tint = tint });
            mesh.SetNextVertex(new Vertex { position = new Vector3(fraction * size.x, size.y, Vertex.nearZ), tint = tint });
        }
        Stop(0, 12);
        Stop(.35f, 24);
        Stop(.66f, 207);
        Stop(1, 243);
        mesh.SetAllIndices(new ushort[] { 0,2,1, 2,3,1, 2,4,3, 4,5,3, 4,6,5, 6,7,5 });
    }

    static void Exit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.ExitPlaymode();
#else
        Application.Quit();
#endif
    }

    void OnDestroy()
    {
        if (titleFont) Destroy(titleFont);
    }
}
