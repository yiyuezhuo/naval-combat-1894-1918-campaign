using System.Text;
using CoreUtils;
using NavalCombat.Application;
using NavalCombat.Avalonia.Resources;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using UnityEngine.UIElements;
using FontAsset = UnityEngine.TextCore.Text.FontAsset;

namespace NavalCombat.Unity
{

[DefaultExecutionOrder(100)]
[RequireComponent(typeof(UIDocument))]
public sealed partial class NavalGame : MonoBehaviour
{
    static INavalBattleHost pendingHost;
    INavalBattleHost host;
    NavalPortraitPreferences Portraits => host != null ? NavalPortraitPreferences.Campaign : NavalPortraitPreferences.Scenario;

    static readonly int[] SpeedRates = { 1, 5, 20, 60, 120, 480 };
    public static bool StructuralDamageSinking
    {
        get => PlayerPrefs.GetInt("Naval.StructuralDamageSinking", 1) != 0;
        set => PlayerPrefs.SetInt("Naval.StructuralDamageSinking", value ? 1 : 0);
    }
    public static Toggle StructuralDamageRuleField(bool enabled) => new Toggle(Message(
        "Sink ships above 1000% damage", "損傷が1000%を超えた艦は沈没", "损伤超过 1000% 时沉没", "損傷超過 1000% 時沉沒"))
        { name = "settingsStructuralDamageSinking", value = enabled };

    static string ImmobileRuleKey(bool campaign) => campaign ? "Naval.CampaignResolveImmobileShips" : "Naval.ResolveImmobileShips";
    public static bool PreferredImmobileShipRule(bool campaign) => PlayerPrefs.GetInt(ImmobileRuleKey(campaign), campaign ? 1 : 0) != 0;
    public static void SetPreferredImmobileShipRule(bool campaign, bool enabled) => PlayerPrefs.SetInt(ImmobileRuleKey(campaign), enabled ? 1 : 0);
    public static Toggle ImmobileShipRuleField(bool enabled) => new Toggle(Message(
        "Count immobilized ships as sunk after battle", "戦闘後に航行不能艦を沈没扱いにする",
        "战后将无法恢复机动的舰船判沉", "戰後將無法恢復機動的艦船判沉"))
    {
        name = "settingsImmobileShips", value = enabled,
        tooltip = Message(
            "At scenario end, immobile ships count as sunk if there are enemy ships but no friendly ships within 36,000 yards.",
            "シナリオ終了時、36,000ヤード以内に味方艦がおらず敵艦がいる航行不能艦は沈没扱いになります。",
            "剧本结束时，在36000码内没有友方舰船且有敌方舰船的不可机动舰船算成沉没。",
            "劇本結束時，在36000碼內沒有友方艦船且有敵方艦船的不可機動艦船算成沉沒。")
    };

    static string LeaderRuleKey(bool campaign) => campaign ? "Naval.CampaignLeaderRules" : "Naval.LeaderRules";
    public static LeaderRuleMode PreferredLeaderRules(bool campaign) => (LeaderRuleMode)Math.Clamp(
        PlayerPrefs.GetInt(LeaderRuleKey(campaign), (int)(campaign ? LeaderRuleMode.Enhanced : LeaderRuleMode.Classic)), 0, 2);
    public static void SetPreferredLeaderRules(bool campaign, LeaderRuleMode rules) =>
        PlayerPrefs.SetInt(LeaderRuleKey(campaign), (int)rules);
    public static DropdownField LeaderRulesField(string label, LeaderRuleMode mode) =>
        new DropdownField(label, new()
        {
            NavalText.Instance.Get("None"),
            Message("Classic", "クラシック", "经典", "經典"),
            Message("Enhanced", "強化", "增强", "增強")
        }, (int)mode) { name = "settingsLeaderRules" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetHost() => pendingHost = null;

    public static void LaunchBattle(INavalBattleHost battleHost)
    {
        if (pendingHost != null) throw new InvalidOperationException("A naval battle is already loading.");
        pendingHost = battleHost ?? throw new ArgumentNullException(nameof(battleHost));
        try { UnityEngine.SceneManagement.SceneManager.LoadScene("NavalCombat"); }
        catch { pendingHost = null; throw; }
    }

    public BattleSession Session { get; private set; }
    public NavalWorld World { get; private set; }
    public bool Ready { get; private set; }
    public string LastError { get; private set; }
    VisualElement root;
    RuntimeErrors errors;
    PanelSettings panelSettings;
    PanelTextSettings textSettings, previousTextSettings;
    readonly Dictionary<string, FontAsset> fontAssets = new();
    UnityScenarioSource source;
    readonly CancellationTokenSource lifetime = new();
    List<ScenarioCatalogEntry> catalog = new(), filtered = new();
    ScenarioCatalogEntry chosen;
    IShipGroupMember selectedPost, selection;
    int previewRevision;
    Texture2D scenarioBackground;
    CancellationTokenSource previewCancellation;
    bool busy, modal, refreshing;
    int lastTextExitFrame = -1;
    float nextRefresh;
    float noticeUntil;
    string notice;
    SimulationSpeed modalSpeed;
    BattlePhase lastPhase;
    NavalCoastline coastline;
    NavalAudio audioPlayer;
    readonly Dictionary<ShipLog,Label> mapLabels = new();
    public string CurrentScreen { get; private set; } = "archive";
    T Q<T>(string name) where T:VisualElement => root.Q<T>(name);
    static string L(string key, params object[] args) => NavalText.Instance.Text("Ui.Shell."+key,args);
    void Click(string name, Action action) => Q<Button>(name).clicked += () => Execute(action);
    void Execute(Action action) { try { action(); } catch(Exception e) when(e is ArgumentException or InvalidOperationException) { OpenCommandError(e.Message); } catch(Exception e) { Error(e); } }
    void Error(Exception e) { LastError=e.ToString();Q<Label>("status").text=e.Message;Debug.LogException(e); }

    FontAsset GetFontAsset(string name, bool systemFont = false)
    {
        if (fontAssets.TryGetValue(name, out var fontAsset))
            return fontAsset;

        if (systemFont)
            fontAsset = FontAsset.CreateFontAsset(name, "Regular", 32);
        else if (Resources.Load<Font>("Naval/Fonts/" + name) is Font sourceFont)
            fontAsset = FontAsset.CreateFontAsset(sourceFont);

        fontAssets.Add(name, fontAsset);
        return fontAsset;
    }

    void ApplyLanguageFont()
    {
        var english = GetFontAsset("NotoSans-Regular");
        var japanese = GetFontAsset("NotoSansJP-Regular");
        var simplifiedChinese = GetFontAsset("NotoSansSC-Regular");
        var traditionalChinese = GetFontAsset("NotoSansTC-Regular");
        var primary = NavalText.Instance.Culture switch
        {
            "ja-JP" => japanese,
            "zh-CN" => simplifiedChinese,
            "zh-TW" => traditionalChinese,
            _ => english
        };
        primary = primary ?? simplifiedChinese ?? GetFontAsset("Microsoft JhengHei", systemFont: true)
            ?? GetFontAsset("Arial", systemFont: true);

        var fallbacks = new List<FontAsset>();
        foreach (var font in new[] { english, japanese, simplifiedChinese, traditionalChinese })
            if (font != null && font != primary)
                fallbacks.Add(font);
        if (simplifiedChinese == null && japanese == null && GetFontAsset("Yu Gothic", systemFont: true) is FontAsset systemJapanese)
            fallbacks.Add(systemJapanese);

        textSettings.fallbackFontAssets = fallbacks;
        textSettings.defaultFontAsset = primary;
        root.style.unityFontDefinition = primary != null ? FontDefinition.FromSDFFont(primary) : StyleKeyword.Null;
    }

    async void Start()
    {
        var document = GetComponent<UIDocument>();
        root = document.rootVisualElement;
        SetupDialogFrame();
        errors = new RuntimeErrors(root);
        NavalHostServices.InitializeLanguage();
        GameUiTheme.AttachDropdowns(root);
        panelSettings = document.panelSettings;
        previousTextSettings = panelSettings.textSettings;
        textSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
        ApplyLanguageFont();
        panelSettings.textSettings = textSettings;
        NavalHostServices.Configure();
        source=new UnityScenarioSource(Path.Combine(UnityEngine.Application.streamingAssetsPath,"NavalCombat"));
        World=gameObject.AddComponent<NavalWorld>();
        var accent = new CustomStyleProperty<Color>("--ui-accent");
        root.RegisterCallback<CustomStyleResolvedEvent>(e =>
        {
            if (e.customStyle.TryGetValue(accent, out var color)) World.SelectionColor = color;
        });
        var coastObject=new GameObject("Coastlines");coastObject.transform.SetParent(World.EnvironmentRoot,false);coastline=coastObject.AddComponent<NavalCoastline>();
        GameMusic.Enter(this);
        audioPlayer=gameObject.AddComponent<NavalAudio>();
        var coast=Q<DropdownField>("coastline");coast.choices=new(){"None","50m","10m"};coast.SetValueWithoutNotify("None");
        coast.RegisterValueChangedCallback(e=> {if(e.target==coast && e.newValue==coast.value && Session?.GameState!=null)coastline.Load(World,e.newValue);});
        Q<Toggle>("music").SetValueWithoutNotify(GameMusic.Tactical.Enabled);
        Q<Toggle>("music").RegisterValueChangedCallback(e=>GameMusic.Tactical.Enabled=e.newValue);
        Q<Toggle>("sound").RegisterValueChangedCallback(e=>audioPlayer.EffectsEnabled=e.newValue);
        var language=Q<DropdownField>("language");language.choices=NavalText.LanguageNames.ToList();
        language.SetValueWithoutNotify(language.choices[Array.IndexOf(NavalText.Cultures,NavalText.Instance.Culture)]);
        language.RegisterValueChangedCallback(_ => ApplyLanguage(language.index));
        var list=Q<ListView>("scenarios");list.fixedItemHeight=28;
        list.makeItem=()=> {var label=new Label();label.AddToClassList("scenario-row");return label;};
        list.bindItem=(e,i)=>{((Label)e).text=CatalogLabel(filtered[i]);e.tooltip=CatalogLabel(filtered[i]);};
        list.selectionChanged += items=> {var entry=items.OfType<ScenarioCatalogEntry>().FirstOrDefault();if(entry!=null)Preview(entry);};
        list.itemsChosen += _=>LoadChosen();
        Q<TextField>("search").RegisterValueChangedCallback(_=>Filter());
        Click("load",LoadChosen);Click("back",ReturnToArchive);
        Click("viewScenarioImage",ViewScenarioImage);
        Click("archiveSettings",OpenSettingsDialog);
        Click("archiveReplays",OpenReplayLibrary);
        bool fromMenu = MenuNavigation.Entry == MenuNavigation.Scenarios;
        Q<Label>("archiveTitle").parent.EnableInClassList("hidden", fromMenu);
        Q<Button>("archiveMainMenu").EnableInClassList("hidden", !fromMenu);
        Click("archiveMainMenu", MenuNavigation.Return);
        Click("role",()=>StartParticipation(selectedPost.GetParentGroup()==null
            ? BattleParticipationMode.FleetCommand : BattleParticipationMode.RolePlaying));
        Click("observer",()=>StartParticipation(BattleParticipationMode.Observer));
        Click("fleetTurns",OpenFleetSeats);
        Click("pause",()=>Session?.TogglePause());
        foreach(var speed in SpeedRates) {var value=speed;Click("speed"+speed,()=>Session?.SetSimulationSpeed((SimulationSpeed)value));}
        Click("chart",()=>World.SetMode("Chart"));Click("threeD",()=>World.SetMode("3D"));
        Click("bridge",()=> {if(selection is ShipLog)World.SetMode("Bridge");});
        Click("follow",()=>World.Follow=!World.Follow);
        Click("fit",()=>World.Fit());
        Q<Slider>("scale").RegisterValueChangedCallback(e=>World.DisplayScale=e.newValue);
        Click("menu",()=>{if(CurrentScreen=="battle")OpenPause();else OpenSettingsDialog();});
        Click("report",OpenReport);
        SetupMapInput();
        // A numeric field may lose focus before Update reads the last digit typed into it.
        root.RegisterCallback<FocusOutEvent>(e=>
        {
            if(ViewKeys.IsTextInput(e.target as VisualElement))lastTextExitFrame=Time.frameCount;
        },TrickleDown.TrickleDown);
        root.RegisterCallback<PointerDownEvent>(e=>{if(contextMenu!=null && e.target is VisualElement target && !contextMenu.Contains(target))CloseContext();},TrickleDown.TrickleDown);
        // The HUD portrait binds to the battle's preferences during panel setup.
        host = pendingHost;
        pendingHost = null;
        SetupPanels();
        tooltips.AttachTooltip(Q<Button>("fleetTurns"), above:true);
        tooltips.AttachTooltip(Q<Button>("observer"), above:true);
        Localize();
        var startScenario = fromMenu && host == null ? MenuNavigation.InitialScenario : null;
        ShowScreen(startScenario == null ? "archive" : "loading");
        if(host != null)
        {
            try
            {
                Session=new BattleSession(source);
                host.Load(Session);
                AttachBattlePresentation();
                StartParticipation(BattleParticipationMode.FleetCommand);
                Ready=true;
            }
            catch(Exception e){OpenFault(e.Message,e.ToString());}
            return;
        }
        try
        {
            catalog=(await source.ScanScenariosAsync(lifetime.Token)).ToList();
            if (startScenario != null) await OpenScenarioAsync(startScenario);
            else
            {
                Filter();
                Q<Label>("status").text=L("ValueScenariosFound",catalog.Count);
            }
            Ready=true;
        }
        catch(Exception e){if(this!=null)Error(e);}
    }
    void ApplyLanguage(int index)
    {
        NavalText.Instance.SetLanguage(NavalText.Cultures[index]);
        ApplyLanguageFont();
        Localize();
        RefreshSelection(true);
        if(CurrentScreen=="briefing")BuildPosts();
        if (chosen != null && CurrentScreen=="archive") Preview(chosen);
    }
    void Localize()
    {
        Q<Button>("archiveReplays").text=Message("Replays","リプレイ","回放","回放");
        scenarioFogOfWar.text=U("Ui.Fog-of-War");
        var wasRefreshing=refreshing;
        refreshing=true;
        try
        {
        root.Query<VisualElement>().ForEach(e=> {if(e.tooltip?.StartsWith("Ui.")==true){var text=NavalText.Instance.Text(e.tooltip);if(e is TextElement t)t.text=text;else if(e is Toggle toggle)toggle.label=text;}});
        var fleetTurns=Q<Button>("fleetTurns");
        fleetTurns.text=L("TurnBasedBattle");
        tooltips.UpdateTooltip(fleetTurns,L("TurnBasedBattleHint"));
        var observer=Q<Button>("observer");
        observer.text=L("EnterAsObserver");
        tooltips.UpdateTooltip(observer,L("ObserverHint"));
        Q<Label>("archiveVersion").text=UnityEngine.Application.version;
        int lang=Array.IndexOf(NavalText.Cultures,NavalText.Instance.Culture);
        string T(string en,string ja,string cn,string tw)=>new[]{en,ja,cn,tw}[lang];
        Q<Button>("menu").text=T("Menu","メニュー","菜单","選單");LocalizeHud();LocalizeDivisionOrders();LocalizeCatalog();
        Q<TextField>("search").label=T("Search","検索","搜索","搜尋");
        headingSlider.label=T("Course °","針路 °","航向 °","航向 °");headingField.label="";
        speedSlider.label=T("Speed kn","速力 kn","航速 kn","航速 kn");speedField.label="";
        Q<Slider>("scale").label=T("Scale","縮尺","比例","比例");
        Q<DropdownField>("coastline").label=T("Coast","海岸","海岸","海岸");
        Q<Toggle>("music").label=T("Music","音楽","音乐","音樂");
        Q<Toggle>("sound").label=T("Sound","効果音","音效","音效");
        }
        finally {refreshing=wasRefreshing;}
    }
    void Filter()
    {
        var query=Q<TextField>("search").value??"";
        filtered=catalog.Where(s=>MatchesFilters(s) && (s.GetDisplayName(NavalText.Instance.Culture).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 || s.DisplayName.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
        Q<ListView>("scenarios").itemsSource=filtered;Q<ListView>("scenarios").Rebuild();
        if(filtered.Count>0){Q<ListView>("scenarios").SetSelectionWithoutNotify(new[]{0});Preview(filtered[0]);}
        else
        {
            chosen=null;previewCancellation?.Cancel();previewRevision++;
            Q<Label>("scenarioTitle").text="";
            ClearScenarioPreview();
        }
    }
    void ClearScenarioPreview()
    {
        Q<Button>("load").SetEnabled(false);
        Q<MarkdownRenderer>("scenarioMarkdown").value="";
        Q<ScrollView>("scenarioScroll").scrollOffset=Vector2.zero;
        Q<Button>("viewScenarioImage").AddToClassList("hidden");
        Q<VisualElement>("scenarioPanel").RemoveFromClassList("has-background");
        Q<Image>("scenarioBackground").image=null;
        if(scenarioBackground!=null)Destroy(scenarioBackground);
        scenarioBackground=null;
    }
    void ViewScenarioImage()
    {
        if(scenarioBackground==null)return;
        var picture=new Image { name="scenarioImageFull",image=scenarioBackground,scaleMode=ScaleMode.ScaleToFit };
        PushDialog(Q<Label>("scenarioTitle").text,picture,dispose:()=>picture.image=null,size:"large");
    }
    async Task LoadScenarioBackground(string path,CancellationToken token)
    {
        if(string.IsNullOrWhiteSpace(path))return;
        try
        {
            var relative=ContentFiles.Relative(path);
            if(!relative.StartsWith("Pictures/Backgrounds/",StringComparison.OrdinalIgnoreCase))return;
            var file=ContentFiles.Current.Resolve(relative);
            if(!File.Exists(file))return;
            using var request=UnityWebRequestTexture.GetTexture(new Uri(Path.GetFullPath(file)).AbsoluteUri,true);
            var operation=request.SendWebRequest();
            while(!operation.isDone)
            {
                if(token.IsCancellationRequested){request.Abort();return;}
                await Task.Yield();
            }
            if(token.IsCancellationRequested || this==null)return;
            if(request.result!=UnityWebRequest.Result.Success)throw new IOException(request.error);
            scenarioBackground=DownloadHandlerTexture.GetContent(request);
            if(scenarioBackground==null)return;
            scenarioBackground.name=Path.GetFileName(file);
            scenarioBackground.wrapMode=TextureWrapMode.Clamp;
            Q<Image>("scenarioBackground").image=scenarioBackground;
            Q<VisualElement>("scenarioPanel").AddToClassList("has-background");
            Q<Button>("viewScenarioImage").RemoveFromClassList("hidden");
        }
        catch(Exception e)
        {
            if(!token.IsCancellationRequested)Debug.LogWarning($"Cannot load scenario background {path}: {e.Message}");
        }
    }
    static string ForceSummary(int ships,int batteries)
    {
        string vessels=ships==1 && NavalText.Instance.Culture=="en"?"1 ship":L("ValueShips",ships);
        if(batteries==0)return vessels;
        string shore=Message(batteries==1?"1 coast battery":$"{batteries} coast batteries",
            $"海岸砲台 {batteries} 基",$"{batteries} 座岸炮阵地",$"{batteries} 座岸砲陣地");
        return ships==0?shore:vessels+" · "+shore;
    }
    async void Preview(ScenarioCatalogEntry entry)
    {
        previewCancellation?.Cancel();previewCancellation?.Dispose();previewCancellation=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var previewToken=previewCancellation.Token;
        chosen=entry;int revision=++previewRevision;Q<Label>("scenarioTitle").text=CatalogLabel(entry);
        ClearScenarioPreview();
        try
        {
            var p=await source.LoadPreviewAsync(entry.Id,previewToken);if(this==null || revision!=previewRevision)return;
            const string lineBreak="  \n"; // Markdown hard break
            var schedule=p.EndTime is { } end
                ? L("BattleTimeRange",p.StartTime,end).Replace("\n",lineBreak)
                : $"{p.StartTime:yyyy-MM-dd HH:mm zzz}";
            Q<MarkdownRenderer>("scenarioMarkdown").value=
                schedule+lineBreak+
                $"{NavalText.Instance.Get("VisibilityDescription."+p.Visibility)} · {NavalText.Instance.Get("Sea State (Beaufort): {0}",p.SeaStateBeaufort)}{lineBreak}"+
                ForceSummary(p.ShipCount,p.LandBatteryCount)+"\n\n"+
                string.Join(lineBreak,p.Sides.Select(s=>s.Name+" · "+
                    (p.LandBatteryCount==0?s.ShipCount.ToString():ForceSummary(s.ShipCount,s.LandBatteryCount))))+"\n\n"+
                p.Description+(p.CanStart?"":"\n\n"+p.UnavailableReason);
            Q<Button>("load").SetEnabled(p.CanStart&&!busy);
            await LoadScenarioBackground(p.BackgroundPicturePath,previewToken);
        }
        catch(Exception e){if(this!=null && revision==previewRevision && e is not OperationCanceledException)Error(e);}
    }
    void LoadChosen() { _ = LoadSelectedAsync(); }
    public Task OpenScenarioAsync(string scenarioId)
    {
        if(busy)throw new InvalidOperationException("A scenario is already loading.");
        chosen=catalog.FirstOrDefault(s=>s.Id==scenarioId) ?? throw new ArgumentException("Unknown scenario",nameof(scenarioId));
        return LoadSelectedAsync();
    }
    async Task LoadSelectedAsync()
    {
        if(chosen==null || busy)return;
        StopTutorial();
        ClearDialogs();
        previewCancellation?.Cancel();previewRevision++;
        busy=true;Q<Button>("load").SetEnabled(false);Q<Label>("status").text="…";
        try
        {
            if(Session!=null)
            {
                Session.SetSimulationSpeed(SimulationSpeed.Paused);
                Session.GunneryShotsResolved-=OnShots;
                StopAgents();
                if(Session.UsesFleetTurns) Session.ReturnToScenarioSelection();
            }
            NavalHostServices.Configure();Session=new BattleSession(source);
            var loaded=await Session.LoadScenarioAsync(chosen.Id,lifetime.Token);if(this==null)return;
            if(!loaded)throw new InvalidOperationException(Session.ErrorMessage+"\n"+Session.ErrorDetails);
            AttachBattlePresentation();
            if (chosen.Id is TutorialScenario or MediumTutorialScenario)
            {
                StartParticipation(BattleParticipationMode.FleetCommand);
                return;
            }
            Q<Label>("briefTitle").text=chosen.GetDisplayName(NavalText.Instance.Culture);BuildPosts();ShowScreen("briefing");
        }
        catch(Exception e){if(this!=null && e is not OperationCanceledException)OpenFault(e.Message,e.ToString());}
        finally {busy=false;}
    }
    void AttachBattlePresentation()
    {
        var state = Session.GameState.scenarioState;
        if (!state.structuralDamageRuleChosen)
        {
            state.sinkOnStructuralDamage = StructuralDamageSinking;
            state.structuralDamageRuleChosen = true;
        }
        if (!state.immobileShipRuleChosen)
        {
            state.resolveImmobileShips = PreferredImmobileShipRule(host != null);
            state.immobileShipRuleChosen = true;
        }
        if (!state.leaderRulesChosen)
        {
            state.leaderRules = PreferredLeaderRules(host != null);
            state.leaderRulesChosen = true;
        }
        Session.GameState.PrepareLeaderInfluence();
        Session.GunneryShotsResolved += OnShots;
        Session.GameState.InitializeLeaderEmbarkation();
        IndexCommanders();
        World.Attach(Session);selection=null;selectedPost=Session.RootGroups.FirstOrDefault();
        SetSunkenShipsVisible(false);
        ClearWreckMarkers();
        foreach(var label in mapLabels.Values)label.RemoveFromHierarchy();mapLabels.Clear();
        foreach(var ship in Session.GameState.shipLogs)
        {
            var label=new Label(ship.GetMemberName()){pickingMode=PickingMode.Ignore};label.AddToClassList("ship-label");
            mapInput.Insert(mapInput.IndexOf(raidLayer),label);
            mapLabels.Add(ship,label);
        }
        coastline.Load(World,Q<DropdownField>("coastline").value);audioPlayer.Attach(Session,World);
    }
    void OnShots(IReadOnlyList<GunneryShotResolvedEvent> shots,SimulationSpeed speed)=>World.QueueShots(shots);
    void BuildPosts()=>BuildPostTree();
    public void StartParticipation(BattleParticipationMode mode)
    {
        // Initial raid planning must use the same contacts as the running battle.
        Session.GameState.SetFogOfWar(scenarioFogOfWar.value);
        bool freshStart=host?.Resuming != true;
        if(mode==BattleParticipationMode.Observer)Session.StartObserverBattle(freshStart);
        else if(mode==BattleParticipationMode.RolePlaying)Session.StartRolePlayingBattle(selectedPost.objectId,freshStart);
        else Session.StartBattle(selectedPost.GetRootParent().objectId,freshStart);
        EnterBattle();
    }
    void EnterBattle()
    {
        displayedFleet=Session.PlayerRootGroupId;
        RefreshFleetTurnControls();
        var initialShip=Session.GetInitialSelectedShip(selectedPost?.objectId);
        if(Session.UsesFleetTurns && initialShip==null)
            initialShip=Session.GameState.shipLogsOnMap.FirstOrDefault(Session.IsPlayerSideMember);
        ShowScreen("battle");Select(initialShip);
        World.FrameBattleStart(host != null, initialShip);
        if(Session.UsesFleetTurns) { lastPhase=Session.Phase; return; }
        if(host==null && Session.CurrentScenarioId==TutorialScenario) tutorial=new BasicBattleTutorial(this);
        else if(host==null && Session.CurrentScenarioId==MediumTutorialScenario) tutorial=new FormationTutorial(this);
        else if(!PlayerPrefs.HasKey(HelpSeenKey))OpenHelp(true);
        lastPhase=Session.Phase;
    }
    public void Select(IShipGroupMember member)
    {
        selectedCardId=null;
        if((member is ShipLog ship && !Session.CanDisplay(ship)) || (member is ShipGroup && !Session.CanInspect(member)))
            member=null;
        bool changed=selection!=member;
        if(changed)CancelRaidEdit();
        FinishOrderEdit();
        selection=member;Session.SelectedObjectId=member?.objectId;
        World.SelectedRangeShip=member as ShipLog;
        var mapShip=member as ShipLog ?? (member as ShipGroup)?.Walk<ShipLog>().FirstOrDefault();
        World.SelectedId=mapShip?.objectId;
        hudRight.style.display=member==null?DisplayStyle.None:DisplayStyle.Flex;
        RefreshSelection(true);
        RefreshContactPresentation();
        if(changed)RefreshInspector(details:true);
        SyncTreeSelection(member);
    }
    static string Message(string en,string ja,string cn,string tw)=>NavalText.Instance.Culture switch {"ja-JP"=>ja,"zh-CN"=>cn,"zh-TW"=>tw,_=>en};
    void NotifyUser(string message){notice=message;noticeUntil=Time.unscaledTime+5;Q<Label>("status").text=message;}
    public bool TryIssueMapCourse(double latitude,double longitude)
    {
        string reason=null;
        if(Session?.Phase!=BattlePhase.Running)
            reason=Message("No battle is running.","戦闘は進行していません。","当前没有正在进行的战斗。","目前沒有正在進行的戰鬥。");
        else if(Session.ParticipationMode==BattleParticipationMode.Observer)
            reason=Message("Observer mode is read-only.","観戦モードでは命令できません。","观察者模式只能查看，不能下令。","觀察者模式只能查看，不能下令。");
        else if(selection==null)reason=L("SelectAShipOrGroup");
        else if(!Session.IsPlayerMember(selection))
            reason=Session.IsPlayerSideMember(selection)?Message("This friendly unit is outside your command.","この友軍は指揮下にありません。","该友军不在你的指挥权限内。","該友軍不在你的指揮權限內。"):L("EnemyShipInformationOnly");
        var ship=selection as ShipLog;
        if(reason==null && (ship==null || ship.mapState!=MapState.Deployed || ship.operationalState!=ShipOperationalState.Operational || ship.IsLandBattery()))
            reason=Message("Select an operational ship at sea to order a course.","航行可能な艦を選択してください。","请选择在图上可航行的舰船下达航向。","請選擇在圖上可航行的艦船下達航向。");
        if(reason!=null){NotifyUser(reason);return false;}
        Session.IssueIndependentCourseOrder(ship.objectId,latitude,longitude);
        RefreshDivisionOrders(ship);
        tutorial?.CourseOrdered(ship);
        return true;
    }
    bool CanCenterOn(ShipLog ship)=>ship!=null && ship.IsOnMap() && Session.CanDisplay(ship);
    void CenterSelectedShip()
    {
        var ship=SelectedShip;
        if(!CanCenterOn(ship))return;
        if(World.ViewMode=="Bridge")World.SetMode("3D");
        World.CenterOn(ship);
    }
    void RefreshSelection(bool rebuild)
    {
        if(root==null)return;
        bridgeButton.SetEnabled(selection is ShipLog s && s.IsOnMap() && !IsSelectedContact);
        centerButton.SetEnabled(CanCenterOn(SelectedShip));
        RefreshShipReadiness(SelectedShip);
        if(selection==null)return;
        shipSection.text=selection.GetMemberName();
        refreshing=true;
        if(selection is ShipLog ship)
        {
            var shipClass=ship.shipClass;
            var classLabel=L("ValueClass",NavalDisplayNames.Global(shipClass.name));
            shipStats.text=$"{NavalMapShipNames.FormatShipType(shipClass,shipNamePrefix)} · {shipClass.displacementTons:N0} t · {classLabel}";
            if (!IsSelectedContact)
            {
                // Map and formation orders change these targets without selecting a different ship.
                void SyncOrder(FloatField field, double value)
                {
                    if (field == pendingOrder.field) return;
                    if (!rebuild && root.focusController?.focusedElement is VisualElement focus &&
                        (field == focus || field.Contains(focus))) return;
                    if (rebuild || field.value != (float)value) field.SetValueWithoutNotify((float)value);
                }
                SyncOrder(headingField, ship.desiredHeadingDeg);
                SyncOrder(speedField, ship.desiredSpeedKnots);
            }
        }
        else
        {
            var ships=((ShipGroup)selection).Walk<ShipLog>().ToList();
            int batteries=ships.Count(s=>s.IsLandBattery());
            shipStats.text=ForceSummary(ships.Count-batteries,batteries)+"\n"+string.Join("\n",ships.Select(s=>$"{s.GetMemberName()} · {s.speedKnots:0.0} kn · {s.mapState}"));
        }
        refreshing=false;
    }
    void ShowScreen(string name)
    {
        battleClockTooltip.AddToClassList("hidden");
        if(name=="battle")RefreshBattleClock();
        audioPlayer.SetPresentationState(name=="battle",modal,World);
        CancelMapGestures();
        CurrentScreen=name;foreach(var screen in new[]{"archive","briefing","battle"})Q<VisualElement>(screen).EnableInClassList("hidden",screen!=name);
        if(name!="archive")ClearScenarioPreview();
        if(name!="battle"){World.EndDeckWalk();ClearOfficerCards();}
        World.ViewCamera.enabled=true;World.ViewCamera.cullingMask=name=="battle"?~(1<<NavalWorld.PreviewLayer):0;
        root.EnableInClassList("archive-screen",name=="archive");
        root.EnableInClassList("replay-screen",name=="replay");
        root.EnableInClassList("briefing-screen",name=="briefing");
        root.EnableInClassList("battle-hud",name=="battle");if(name!="battle"){World.HideShipPreview();hudLeaderPortrait?.SetSuspended(true);}
        World.enabled=name=="battle";
    }
    void OpenModal(bool report){if(report)OpenReport();else OpenPause();}
    void ShowReport()=>OpenReport();
    string ReportText()
    {
        var text=new StringBuilder(Session.EndReason??Session.ScenarioTitle);
        if(Session.Victory!=null)foreach(var side in Session.Victory.sideVictoryStatuses)
        {
            text.AppendLine().AppendLine($"{side.name} · {NavalText.Instance.GetEnum(side.victoryLevel)} · {L("VictoryPointsFormat",side.victoryPoint.ToString("0.0"))} · {L("LossPointsFormat",side.lossVictoryPoint.ToString("0.0"))} · {side.selfLossRatio*100:0.##}%");
            foreach(var loss in side.shipTypeLossItems.Where(i=>i.sunk+i.heavy+i.medium>0))text.AppendLine(L("ValueValueSunkValueHeavilyDamaged",NavalText.Instance.GetEnum(loss.shipType),loss.sunk,loss.heavy));
        }
        foreach(var group in Session.RootGroups)
        {
            text.AppendLine().AppendLine().AppendLine(group.GetMemberName());
            foreach(var ship in group.Walk<ShipLog>())text.AppendLine($"{ship.GetMemberName()} · {ship.mapState} · {ship.damagePoint:0.0}/{ship.shipClass.damagePoint:0.0}");
        }
        return text.ToString();
    }
    void CloseModal()=>CloseDialog();
    public void ReturnToArchive()
    {
        if(busy)return;
        StopAgents();
        StopTutorial();
        if(Session!=null){Session.SetSimulationSpeed(SimulationSpeed.Paused);Session.GunneryShotsResolved-=OnShots;Session.ReturnToScenarioSelection();}
        ClearDialogs();selection=null;World.Gunfire.Reset();ShowScreen("archive");_ = RefreshCatalogAsync();
    }
    void Update()
    {
        if(root==null || errors.HandleInput())return;
        if(Replay!=null){UpdateReplay();return;}
        if(handoff!=null){localAgents?.Pump(paused:true);return;}
        if(CurrentScreen=="battle" && Session?.UsesFleetTurns==true && RefreshFleetTurnControls())return;
        audioPlayer.SetPresentationState(CurrentScreen=="battle",modal,World);
        UpdateMapTouch();
        var keyboard=Keyboard.current;
        if(keyboard?.escapeKey.wasPressedThisFrame==true)
        {
            if(contextMenu!=null)CloseContext();
            else if(modal)CloseModal();
            else if(raidEdit.HasValue)CancelRaidEdit();
            else if(World.OnDeck)World.EndDeckWalk();
            else if(CurrentScreen=="archive" && MenuNavigation.Entry==MenuNavigation.Scenarios)
                MenuNavigation.Return();
            else if(CurrentScreen=="battle")
            {
                if(selection!=null)Select(null);
                else OpenModal(false);
            }
        }
        if(busy || Session?.GameState==null || CurrentScreen!="battle")return;
        TickAgents();
        if(followButton.ClassListContains("command-selected")!=World.Follow)RefreshCameraFollow();
        bool editing=ViewKeys.IsTextInput(root.focusController?.focusedElement as VisualElement);
        if(World.OnDeck)ReadDeckInput(!modal && contextMenu==null && !editing,keyboard);
        if(!modal && contextMenu==null && !editing && keyboard!=null)
        {
            ReadMapNavigation(keyboard);
            if(keyboardZoom.TryRead(mapInput,out var deltaY))ZoomMap(deltaY);
            if(keyboard.spaceKey.wasPressedThisFrame)Session.TogglePause();
            else if(lastTextExitFrame!=Time.frameCount && !keyboard.shiftKey.isPressed &&
                    !keyboard.ctrlKey.wasReleasedThisFrame && ViewKeys.CanRead(mapInput,keyboard))
            {
                bool deck=World.OnDeck;
                for(int digit=deck?0:1;digit<=(deck?4:9);digit++)
                {
                    var top=digit==0?Key.Digit0:Key.Digit1+(digit-1);
                    var pad=digit==0?Key.Numpad0:Key.Numpad1+(digit-1);
                    if(!keyboard[top].wasPressedThisFrame && !keyboard[pad].wasPressedThisFrame)continue;
                    if(deck) World.SelectDeckIdle((DeckIdle)digit);
                    else Session.RunForMinutes(digit);
                    break;
                }
            }
        }
        var beforeAdvance=Session.GameState.scenarioState.dateTime;
        if(!modal)Session.AdvanceWallClock(tutorial is FormationTutorial lesson
            ? lesson.LimitAdvance(Time.unscaledDeltaTime) : Time.unscaledDeltaTime);
        if(Session.UsesFleetTurns && RefreshFleetTurnControls())return;
        if(Session.AwaitingEndDecision && !modal) OpenEndDecision();
        if(Session.HasPlayerFog)
        {
            if(IsSelectedContact && (!Session.CanDisplay(SelectedShip) ||
                Session.GameState.ContactSince(Session.PlayerRootGroupId,SelectedShip)>beforeAdvance))Select(null);
            if(contextMenu?.userData is ShipLog hit && !Session.CanDisplay(hit))CloseContext();
        }
        if(Session.Phase!=lastPhase){lastPhase=Session.Phase;if(Session.Phase==BattlePhase.Ended)ShowReport();if(Session.Phase==BattlePhase.Faulted)OpenFault(Session.ErrorMessage,Session.ErrorDetails);}
        if(Time.unscaledTime<nextRefresh)return;nextRefresh=Time.unscaledTime+.25f;
        RefreshBattleClock();
        pauseButton.EnableInClassList("command-selected",(int)Session.Speed==0);
        for(int i=0;i<SpeedRates.Length;i++)speedButtons[i].EnableInClassList("command-selected",(int)Session.Speed==SpeedRates[i]);
        battleStatus.text=Time.unscaledTime<noticeUntil?notice:$"{Session.ScenarioTitle} · {Session.ParticipationMode} · {Session.Phase}";
        RefreshSelection(false);
        if(IsSelectedContact)RefreshContactPresentation();

        RefreshPanels();
    }
    void LateUpdate()
    {
        if(errors?.IsOpen == true)return;
        if(Replay!=null){LayoutReplayLabels();return;}
        if(root?.panel!=null && Session!=null && CurrentScreen=="battle"){UpdateMapLabels();UpdateRaidOverlay();UpdateHudPreview();tutorial?.Update();}
    }
    readonly List<VisualElement> labelLeaders=new();
    void UpdateMapLabels()
    {
        var viewport=mapInput;
        var occupied=new List<Rect>();
        visibleWrecks.Clear();
        int usedLeaders=0;
        var area=new Rect(4,25,Mathf.Max(0,viewport.layout.width-8),Mathf.Max(0,viewport.layout.height-29));
        // Give active ships first choice of label space when the wreck overlay is on.
        foreach(var pair in mapLabels.OrderBy(p=>p.Key.objectId==World.SelectedId?0:p.Key.IsOnMap()?1:2))
        {
            var ship=pair.Key;var label=pair.Value;
            bool sunk=World.ShowSunkenShips && NavalWorld.IsSunkenShip(ship);
            if((!ship.IsOnMap() && !sunk) || !Session.CanDisplay(ship))
            {
                label.AddToClassList("hidden");
                if(wreckPins.TryGetValue(ship,out var pin))pin.AddToClassList("hidden");
                continue;
            }
            var name=NavalMapShipNames.Format(ship,shipNamePrefix,trimShipSuffix);
            label.text=sunk?U("Ui.Sunk")+" · "+name:name;
            var p=World.ViewCamera.WorldToScreenPoint(World.DisplayPosition(ship));
            var panel=RuntimePanelUtils.ScreenToPanel(root.panel,new Vector2(p.x,Screen.height-p.y));
            var local=viewport.WorldToLocal(panel);
            bool inView=(World.ViewMode!="Bridge"||World.BridgeLabels) && p.z>0 && area.Contains(local);
            bool pinned=sunk && inView && World.ViewMode=="3D";
            if(sunk && inView)visibleWrecks.Add(ship);
            if(pinned)local=PlaceWreckPin(ship,local,area,occupied);
            else if(wreckPins.TryGetValue(ship,out var oldPin))oldPin.AddToClassList("hidden");
            bool visible=inView && (!hideSmallShipLabels || World.ShipLengthPixels(ship)>=shipLabelMinPixels);
            var measured=label.MeasureTextSize(label.text,0,VisualElement.MeasureMode.Undefined,0,VisualElement.MeasureMode.Undefined);
            float width=Mathf.Min(150,Mathf.Max(30,measured.x+8)),height=Mathf.Max(20,measured.y+4);
            var bounds=pinned?new Rect(local.x+16,local.y-height*.5f,width,height):new Rect(local.x+10,local.y+8,width,height);
            bool Fits(Rect candidate)=>candidate.xMin>=area.xMin && candidate.xMax<=area.xMax && candidate.yMin>=area.yMin && candidate.yMax<=area.yMax
                && !occupied.Any(r=>r.Overlaps(candidate));
            if(visible && shipLabelMode==0)visible=Fits(bounds);
            if(visible && shipLabelMode>=2 && !Fits(bounds))
            {
                bool found=false;
                for(int ring=1;ring<=2&&!found;ring++)
                    for(int i=0;i<8&&!found;i++)
                    {
                        float angle=i*Mathf.PI/4;
                        var candidate=new Rect(local.x+Mathf.Cos(angle)*(width*.5f+12*ring)-width*.5f,
                            local.y+Mathf.Sin(angle)*(height*.5f+14*ring)-height*.5f,width,height);
                        if(Fits(candidate)){bounds=candidate;found=true;}
                    }
                if(!found && shipLabelMode==3)
                {
                    float nearest=float.PositiveInfinity;
                    for(float y=area.yMin;y+height<=area.yMax;y+=height+3)
                        for(float x=area.xMin;x+width<=area.xMax;x+=16)
                        {
                            var candidate=new Rect(x,y,width,height);
                            float score=(candidate.center-local).sqrMagnitude;
                            if(score<nearest && Fits(candidate)){nearest=score;bounds=candidate;found=true;}
                        }
                }
                visible=found;
            }
            if(visible)
            {
                occupied.Add(new Rect(bounds.x-2,bounds.y-1,bounds.width+4,bounds.height+2));
                if(shipLabelMode==3)
                {
                    if(usedLeaders==labelLeaders.Count)
                    {
                        var line=new VisualElement{pickingMode=PickingMode.Ignore};line.AddToClassList("ship-label-leader");
                        viewport.Insert(0,line);labelLeaders.Add(line);
                    }
                    var leader=labelLeaders[usedLeaders++];leader.style.display=DisplayStyle.Flex;
                    var end=new Vector2(Mathf.Clamp(local.x,bounds.xMin,bounds.xMax),Mathf.Clamp(local.y,bounds.yMin,bounds.yMax));
                    var delta=end-local;
                    leader.style.left=local.x;leader.style.top=local.y;leader.style.width=delta.magnitude;
                    leader.style.rotate=new Rotate(Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
                }
            }
            label.EnableInClassList("hidden",!visible);
            label.EnableInClassList("friendly",World.IsBlueSide(ship));
            label.transform.position=new Vector3(bounds.x,bounds.y,0);
        }
        for(int i=usedLeaders;i<labelLeaders.Count;i++)labelLeaders[i].style.display=DisplayStyle.None;
        UpdateWreckHover(area);
        UpdateTrackTimes(viewport,area,occupied);
    }
    void OnApplicationQuit()=>host?.Checkpoint(Session);
    void OnApplicationPause(bool paused){if(paused)host?.Checkpoint(Session);}
    void OnDestroy()
    {
        Replay?.Dispose();
        StopAgents();
        errors?.Dispose();
        previewCancellation?.Cancel();
        previewCancellation?.Dispose();
        if(scenarioBackground!=null)Destroy(scenarioBackground);
        World?.HideShipPreview();
        DisposeLeaderPreview();
        if (vesselPlan != null)
            Destroy(vesselPlan);
        while (pages.Count > 0)
            pages.Pop().Dispose?.Invoke();
        lifetime.Cancel();
        lifetime.Dispose();
        if (Session != null)
        {
            Session.SetSimulationSpeed(SimulationSpeed.Paused);
            Session.GunneryShotsResolved -= OnShots;
            if(Session.UsesFleetTurns) Session.ReturnToScenarioSelection();
        }

        if (panelSettings != null && panelSettings.textSettings == textSettings)
            panelSettings.textSettings = previousTextSettings;
        if (textSettings != null)
            Destroy(textSettings);
        foreach (var fontAsset in fontAssets.Values)
            if (fontAsset != null)
                Destroy(fontAsset);
    }
}

}
