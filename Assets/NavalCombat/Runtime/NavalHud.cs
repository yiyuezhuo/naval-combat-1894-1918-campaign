using NavalCombat.Avalonia.Services;
using NavalCombat.Avalonia.ViewModels;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    Button fleetDynamic,fleetOob,bridgeButton,followButton,centerButton,pauseButton;
    readonly Button[] speedButtons=new Button[SpeedRates.Length];
    VisualElement battleScreen,maneuverOrders,damageTable,weaponReadout;
    Label battleStatus,shipStats,shipReadiness,currentManeuver,damageAlerts;
    ScrollView battleLog,shipInspector;
    FloatField headingField,speedField;
    Slider headingSlider,speedSlider;
    ProgressBar damageBar;
    Image vesselImage;
    VisualElement mapScale;
    Label mapNorth,mapScaleText,cursorRange;
    Label battleClock, battleClockTooltip;
    VisualElement viewHint;
    BattleToolbarIcons tooltips;
    (string culture, bool touch, string viewMode, bool deck, bool rightDrag) hintState;
    Label mapConditions;
    (VisibilityDescription visibility, int beaufort, string culture) displayedConditions;
    VisualElement previewSquare;
    VisualElement hudRight,contactPanel;
    Label contactName,contactType,contactCourse,contactDamage,contactArmament;
    bool IsSelectedContact=>Session?.IsContact(SelectedShip)==true;
    static string DelegateAiLabel() => Message("Full AI", "AI委任", "AI 托管", "AI 託管");
    static string ContactTitle()=>Message("Contact","接触艦","接触目标","接觸目標");

    void RefreshCameraFollow()
    {
        followButton.EnableInClassList("command-selected",World.Follow);
        tooltips.UpdateTooltip(followButton,World.Follow
            ? Message("Stop following selection","選択艦の追尾を停止","停止跟随选中舰艇","停止跟隨選中艦艇")
            : Message("Camera follows selection","選択艦を追尾","相机跟随选中舰艇","相機跟隨選中艦艇"));
    }

    void ToggleSunkenShips()=>SetSunkenShipsVisible(!World.ShowSunkenShips);
    void SetSunkenShipsVisible(bool visible)
    {
        World.ShowSunkenShips=visible;
        var button=Q<Button>("sunkenShips");
        var label=visible
            ? Message("Hide sunken ships","沈没艦を非表示","隐藏沉船","隱藏沉船")
            : Message("Show sunken ships","沈没艦を表示","显示沉船","顯示沉船");
        button.EnableInClassList("command-selected",visible);
        tooltips.UpdateTooltip(button,label);
        Q<Button>("touchSunkenShips").text=label;
    }

    void RefreshShipReadiness(ShipLog ship)
    {
        bool show = ship?.IsOnMap() == true && Session.CanInspect(ship) && ship.IsSurpriseRestricted();
        shipReadiness.EnableInClassList("hidden", !show);
        shipReadiness.text = show
            ? U(ship.GetResolvedAwaking() ? "Core.Awaking ({0} min)" : "Core.Sleep ({0} min)",
                ship.GetResolvedAwakeCountdownMinutes())
            : "";
    }

    void RefreshContactPresentation()
    {
        bool contact=IsSelectedContact;
        contactPanel.style.display=contact?DisplayStyle.Flex:DisplayStyle.None;
        shipInspector.style.display=contact?DisplayStyle.None:DisplayStyle.Flex;
        previewMode.style.display=contact?DisplayStyle.None:DisplayStyle.Flex;
        if(!contact)return;
        var ship=SelectedShip;
        contactName.text=ContactTitle()+" · "+ship.GetMemberName();
        contactType.text=shipStats.text;
        contactCourse.text=L("CurrentCourseValue",ship.headingDeg)+" · "+Message("Speed","速力","航速","航速")+$" {ship.speedKnots:0.0} kn";
        var severity=ShipTypeLossItem.ClassifyDamage(ship) switch
        {
            ObservedDamage.Light=>Message("Light","小破","轻伤","輕傷"),
            ObservedDamage.Medium=>Message("Medium","中破","中伤","中傷"),
            ObservedDamage.Heavy=>Message("Heavy","大破","重伤","重傷"),
            ObservedDamage.Sunk=>U("Ui.Sunk"),
            _=>Message("Undamaged","無傷","完好","完好")
        };
        contactDamage.text=L("DamageCondition")+" · "+severity;
        contactArmament.text=L("Armament")+" · "+DesignGuns(ship);
    }

    static string DesignGuns(ShipLog ship)
    {
        var guns=ship.shipClass.batteryRecords.Select(b=>(Caliber:b.shellSizeInch,Count:b.mountLocationRecords.Sum(m=>m.barrels)))
            .Concat(ship.shipClass.rapidFireBatteryRecords.Select(b=>(Caliber:b.GetShellSizeInch(),Count:b.barrelsLevelPort.FirstOrDefault()+b.barrelsLevelStarboard.FirstOrDefault())));
        return string.Join(" · ",guns.GroupBy(b=>b.Caliber).Select(g=>$"{g.Key:0.##}″ ×{g.Sum(b=>b.Count)}"));
    }

    Foldout shipSection,damageSection,armamentSection;
    Label armamentCompact;
    DropdownField previewMode;
    string previewShip;
    float nextPlanUpdate;
    static bool IsHudTarget(VisualElement target)=>HasHudParent(target);
    static bool HasHudParent(VisualElement target){for(var p=target;p!=null;p=p.parent)if(p.ClassListContains("hud-overlay"))return true;return false;}
    // Map elements share the viewport's coordinates, but always draw below the HUD.
    void AddBelowHud(VisualElement element) => mapInput.Insert(mapInput.IndexOf(hudRight),element);

    void SetupBattleHud()
    {
        battleScreen=Q<VisualElement>("battle");
        battleStatus=Q<Label>("status");
        battleLog=Q<ScrollView>("battleLog");
        var parked=new VisualElement{name="hudLegacyControls"};parked.style.display=DisplayStyle.None;root.Add(parked);
        parked.Add(Q<DropdownField>("language"));
        var mast=root.Q<VisualElement>(className:"masthead");
        var leftToolbar=new VisualElement{name="hudLeftToolbar"};mast.Insert(0,leftToolbar);
        var toolbarSurface=new VisualElement{name="hudToolbarSurface"};leftToolbar.Add(toolbarSurface);
        var actions=new VisualElement{name="hudActions"};actions.AddToClassList("hud-actions");toolbarSurface.Add(actions);
        viewHint=Q<VisualElement>("viewHint");
        leftToolbar.Add(viewHint);
        actions.Add(new Button(OpenSettingsDialog){name="settingsButton",text=L("Settings")});
        var timePanel=new VisualElement{name="hudTimePanel"};mast.Add(timePanel);
        var timeControls=new VisualElement{name="hudTimeControls"};timePanel.Add(timeControls);
        battleClock=Q<Label>("clock");
        timeControls.Add(battleClock);
        battleClockTooltip=new Label{name="battleClockTooltip",pickingMode=PickingMode.Ignore};
        battleClockTooltip.AddToClassList("hidden");
        Q<VisualElement>("root").Add(battleClockTooltip);
        battleClock.RegisterCallback<PointerEnterEvent>(evt=>{
            if(evt.pointerType!=UnityEngine.UIElements.PointerType.mouse || !HasBattleTimeRange())return;
            var state=Session.GameState.scenarioState;
            battleClockTooltip.text=L("BattleTimeRange",
                Session.ToScenarioTime(state.beginDateTime),Session.ToScenarioTime(state.endDateTime));
            battleClockTooltip.style.top=battleClockTooltip.parent.WorldToLocal(battleClock.worldBound.max).y;
            battleClockTooltip.BringToFront();
            battleClockTooltip.RemoveFromClassList("hidden");
        });
        battleClock.RegisterCallback<PointerLeaveEvent>(_=>battleClockTooltip.AddToClassList("hidden"));
        var speedControls=new VisualElement{name="hudSpeedControls"};timeControls.Add(speedControls);
        pauseButton=Q<Button>("pause");
        speedControls.Add(pauseButton);
        for(int i=0;i<SpeedRates.Length;i++)
        {
            speedButtons[i]=Q<Button>("speed"+SpeedRates[i]);
            speedControls.Add(speedButtons[i]);
        }
        SetupFleetTurnControls(speedControls);
        timePanel.Add(Q<Button>("menu"));
        fleetDynamic=new Button(()=>OpenFleetDialog(true)){name="fleetDynamic"};
        fleetOob=new Button(()=>OpenFleetDialog(false)){name="fleetOob"};
        actions.Add(fleetDynamic);actions.Add(fleetOob);actions.Add(Q<Button>("report"));
        actions.Add(new Button(ToggleSunkenShips){name="sunkenShips"});
        actions.Add(new Button(OpenRangeDialog){name="rangesButton",text=RangeTitle()});
        var bridgeTools=Q<VisualElement>("bridgeControls");
        toolbarSurface.Add(bridgeTools);
        deckButton=new Button(()=>Execute(()=>OpenDeckWalk(false))){name="deckWalk"};
        bridgeTools.Insert(1,deckButton);
        bridgeRunButton=new Button(()=>Execute(()=>OpenDeckWalk(true))){name="bridgeRun"};
        bridgeTools.Insert(2,bridgeRunButton);
        foreach(var name in new[]{"bridgeLock","bridgeLabels"})
        {
            var toggle=Q<Toggle>(name);var group=new VisualElement();group.AddToClassList("fleet-switch");
            var label=new Label{name=name+"Label",tooltip=toggle.tooltip};
            int index=bridgeTools.IndexOf(toggle);bridgeTools.Insert(index,group);group.Add(label);group.Add(toggle);
            toggle.label=null;toggle.text="";toggle.tooltip=null;
            label.RegisterCallback<ClickEvent>(_=>toggle.value=!toggle.value);
        }
        var height=Q<FloatField>("bridgeHeight");height.label=null;
        var heightGroup=new VisualElement();heightGroup.AddToClassList("bridge-height");bridgeTools.Add(heightGroup);
        heightGroup.Add(new Label{name="bridgeHeightLabel"});heightGroup.Add(height);
        foreach(var n in new[]{"chart","threeD","bridge","follow","resetView","zoomIn","zoomOut","fit"})actions.Add(Q<Button>(n));
        bridgeButton=Q<Button>("bridge");
        followButton=Q<Button>("follow");
        centerButton=new Button(CenterSelectedShip){name="centerSelected"};
        actions.Add(centerButton);

        // Back to front: map, inspector, touch controls, leader portrait.
        SetupMapReference();
        hudRight=root.Q<VisualElement>(className:"inspector-column");
        mapInput.Add(hudRight);
        hudRight.AddToClassList("hud-overlay");
        SetupTouchControls();
        actions.Add(new Button(OpenTracks){name="tracksButton",text=TracksTitle()});
        actions.Add(new Button(() => Session?.DelegateToAi()){name="delegateAi"});
        var log=root.Q<VisualElement>(className:"combat-log");
        SetupOfficerCards(log);
        log.Query<Label>(className:"section-title").ForEach(l=>l.style.display=DisplayStyle.None);
        log.Add(new Button(OpenLogDetails){name="logDetails",text=Message("Details","詳細","显示详情","顯示詳情")});
        contactPanel=new VisualElement{name="contactPanel"};contactPanel.AddToClassList("hud-section");
        hudRight.Insert(0,contactPanel);contactPanel.style.display=DisplayStyle.None;
        contactPanel.Add(contactName=Text("","section-title"));contactPanel.Add(contactType=Text(""));
        contactPanel.Add(contactCourse=Text(""));contactPanel.Add(contactDamage=Text(""));contactPanel.Add(contactArmament=Text(""));
        shipInspector=Q<ScrollView>("inspector");
        shipInspector.horizontalScrollerVisibility=ScrollerVisibility.Hidden;
        shipInspector.contentContainer.style.width=Length.Percent(100);
        shipSection=new Foldout{name="shipSection",value=true};damageSection=new Foldout{name="damageSection",value=true};armamentSection=new Foldout{name="armamentSection",value=true};
        foreach(var section in new[]{shipSection,damageSection,armamentSection})section.AddToClassList("hud-section");
        shipStats=shipInspector.Q<Label>("shipStats");
        maneuverOrders=shipInspector.Q<VisualElement>("maneuverOrders");
        headingField=maneuverOrders.Q<FloatField>("heading");
        speedField=maneuverOrders.Q<FloatField>("speed");
        headingSlider=maneuverOrders.Q<Slider>("headingSlider");
        speedSlider=maneuverOrders.Q<Slider>("speedSlider");
        currentManeuver=maneuverOrders.Q<Label>("currentManeuver");
        damageBar=shipInspector.Q<ProgressBar>("damageBar");
        damageTable=shipInspector.Q<VisualElement>("damageTable");
        damageAlerts=shipInspector.Q<Label>("damageAlerts");
        weaponReadout=shipInspector.Q<VisualElement>("weaponReadout");
        foreach(var child in shipInspector.contentContainer.Children().ToList())parked.Add(child);
        var statsRow=new VisualElement{name="shipStatsRow"};
        shipReadiness=new Label{name="shipReadiness"};
        shipReadiness.AddToClassList("hidden");
        statsRow.Add(shipStats);statsRow.Add(shipReadiness);
        shipSection.Add(statsRow);shipSection.Add(maneuverOrders);shipInspector.Add(shipSection);
        SetupDivisionOrders();
        shipInspector.Add(damageSection);damageSection.Add(damageTable);damageSection.Add(damageAlerts);
        var damageHeader=new VisualElement{name="damageHeader"};
        damageSection.hierarchy.Insert(1,damageHeader);damageHeader.Add(damageBar);
        shipInspector.Add(armamentSection);armamentCompact=new Label{name="armamentCompact"};armamentCompact.AddToClassList("armament-compact");armamentSection.hierarchy.Insert(1,armamentCompact);armamentSection.Add(weaponReadout);
        armamentCompact.style.display=DisplayStyle.None;
        armamentSection.RegisterValueChangedCallback(e=>armamentCompact.style.display=e.newValue?DisplayStyle.None:DisplayStyle.Flex);
        previewMode=new DropdownField(new List<string>{"2D","3D",Message("Hidden","非表示","隐藏","隱藏")},1){name="previewMode"};
        vesselImage=Q<Image>("vesselPlan");previewSquare=new VisualElement{name="previewSquare"};previewSquare.AddToClassList("preview-square");
        hudRight.Add(previewSquare);previewSquare.Add(vesselImage);hudRight.Add(previewMode);
        previewMode.RegisterValueChangedCallback(_=>{previewShip=null;UpdateHudPreview();});
        previewSquare.RegisterCallback<GeometryChangedEvent>(_=>UpdateHudPreview());
        SetupLeaderPreview();
        tooltips=new BattleToolbarIcons(Q<VisualElement>("root"));
        foreach(var (button,icon) in new[]{
            ("settingsButton","settings"),("fleetDynamic","command"),("fleetOob","forces"),
            ("report","battle-balance"),("sunkenShips","report"),
            ("rangesButton","ranges"),("chart","chart-2d"),("threeD","view-3d"),("bridge","bridge"),
            ("follow","camera-follow"),("resetView","reset-view"),("zoomIn","zoom-in"),("zoomOut","zoom-out"),("fit","fit-fleet"),
            ("centerSelected","center-ship"),("tracksButton","tracks"),("helpButton","help"),("delegateAi","delegate-ai")})
            tooltips.Attach(Q<Button>(button),icon);
        LocalizeHud();
    }
    void SetupMapReference()
    {
        var compassSpace=new VisualElement{name="mapCompass",pickingMode=PickingMode.Ignore};
        mapNorth=new Label("N ↑"){name="mapNorth",pickingMode=PickingMode.Ignore};
        compassSpace.Add(mapNorth);
        mapInput.Add(compassSpace);
        mapScale=new VisualElement{name="mapScale",pickingMode=PickingMode.Ignore};
        mapScaleText=new Label{name="mapScaleText",pickingMode=PickingMode.Ignore};
        mapScale.Add(mapScaleText);
        mapInput.Add(mapScale);
        cursorRange=new Label{name="cursorRange",pickingMode=PickingMode.Ignore};
        mapInput.Add(cursorRange);
        mapConditions=new Label{name="mapConditions",pickingMode=PickingMode.Ignore};
        mapInput.Add(mapConditions);
    }
    bool HasBattleTimeRange()
    {
        var state=Session?.GameState?.scenarioState;
        return state!=null && state.hasEndDateTime && state.beginDateTime!=default && state.endDateTime>state.beginDateTime;
    }
    void RefreshBattleClock()
    {
        var state=Session.GameState.scenarioState;
        var text=$"{Session.ToScenarioTime(state.dateTime):yyyy-MM-dd HH:mm:ss} ({Session.TimeZoneOffset.TotalHours:+0.##;-0.##;0})";
        if(HasBattleTimeRange())
        {
            var elapsed=(state.dateTime-state.beginDateTime).TotalSeconds;
            var duration=(state.endDateTime-state.beginDateTime).TotalSeconds;
            text+=$"  {elapsed/duration:0.#%}";
        }
        else battleClockTooltip.AddToClassList("hidden");
        battleClock.text=text;
    }
    void LocalizeHud()
    {
        officerCardsDirty=true;
        if(fleetDynamic==null)return;
        LocalizeLeaderPreview();
        LocalizeTouchControls();
        RefreshViewHint();
        centerButton.tooltip=Message("Center on selected ship","選択艦に視点を移動","定位到选中的舰艇","定位到選取的艦艇");
        Q<Button>("delegateAi").tooltip = DelegateAiLabel()+" · "+Message("Automate maneuver, fire and searchlights at 480×", "操艦・射撃・探照灯を自動化し480倍速へ",
            "将机动、射击、探照灯交给 AI，并切换到 480 倍速", "將機動、射擊、探照燈交給 AI，並切換到 480 倍速");
        fleetDynamic.tooltip=L("DynamicControl");
        fleetOob.tooltip=U("Ui.Order of Battle");
        Q<Button>("report").tooltip=L("ActionReport");
        SetSunkenShipsVisible(World.ShowSunkenShips);
        damageSection.text=L("DamageCondition");armamentSection.text=L("Armament");
        Q<Button>("settingsButton").tooltip=L("Settings");
        Q<Button>("tracksButton").tooltip=TracksTitle();
        Q<Button>("rangesButton").tooltip=RangeTitle();
        Q<Button>("chart").tooltip=Message("2D sea chart","2D 海図","2D 海图","2D 海圖");
        Q<Button>("threeD").tooltip=U("Ui.Scene.ThreeD");
        Q<Button>("zoomIn").tooltip=U("Ui.Shell.ZoomIn");
        Q<Button>("zoomOut").tooltip=U("Ui.Shell.ZoomOut");
        LocalizeDeckActions();
        bridgeButton.tooltip=U("Ui.Bridge.Enter");
        RefreshCameraFollow();
        Q<Button>("fit").tooltip=U("Ui.Shell.FitAllCurrentShipPositions");
        Q<Button>("resetView").tooltip=U("Ui.Shell.Reset");
        Q<Button>("logDetails").text=Message("Details","詳細","显示详情","顯示詳情");
        Q<Label>("bridgeHeightLabel").text=Message("Height (m)","高さ (m)","观察高度（米）","觀察高度（米）");
        if(previewMode!=null){int mode=previewMode.index;previewMode.choices=new(){"2D","3D",Message("Hidden","非表示","隐藏","隱藏")};previewMode.SetValueWithoutNotify(previewMode.choices[Mathf.Clamp(mode,0,2)]);}
    }
    void RefreshHudLog()
    {
        battleLog.Clear();
        foreach(var row in battleTableRows.Take(6))battleLog.Add(Text($"{row[0]}  {row[1]}  {row[2]}","hud-log-line"));
        if(battleTableRows.Count==0)battleLog.Add(Text(Message("No combat events","戦闘記録なし","暂无战斗记录","暫無戰鬥記錄"),"hud-log-line"));
    }
    void RefreshInspectorSummary()
    {
        if(SelectedShip!=null && !IsSelectedContact)
        {
            armamentCompact.text=DesignGuns(SelectedShip);
            var tubes=SelectedShip.shipClass.torpedoSector.mountLocationRecords.Sum(m=>m.barrels);
            armamentCompact.text+=$" · {Message("Tubes","発射管","鱼雷管","魚雷管")} ×{tubes}";
        }
        else armamentCompact.text="";
    }
    void OpenLogDetails()
    {
        if(Session==null)return;
        var rows=Session.GetBattleLogs(int.MaxValue)
            .Select(x=>$"{Session.ToScenarioTime(x.log.time):HH:mm:ss}  {x.ship.GetMemberName()}\n{ShipHistoryBuilder.LogSummary(Session,x.log)}").ToList();
        var list=new ListView{name="logDetailList",itemsSource=rows,virtualizationMethod=CollectionVirtualizationMethod.DynamicHeight,selectionType=SelectionType.None};
        list.makeItem=()=>Text("","log-detail-line");list.bindItem=(e,i)=>((Label)e).text=rows[i];list.AddToClassList("grow");
        PushDialog(L("CombatLog"),list,size:"large");
    }
    void AddMouseIcons(VisualElement item,string mouse)
    {
        void MouseIcon(string button)
        {
            var icon=new Image{vectorImage=Resources.Load<VectorImage>("Naval/HudIcons/mouse-"+button),pickingMode=PickingMode.Ignore};
            if(button=="scroll")icon.AddToClassList("hint-scroll");
            item.Add(icon);
        }
        MouseIcon(mouse);
        if(mouse=="middle" && RightDragEnabled)
        {
            item.Add(Text("/","hint-plus"));
            MouseIcon("right");
        }
    }
    void RefreshViewHint()
    {
        bool touch=root.ClassListContains("touch-input"),bridge=World.ViewMode=="Bridge";
        bool rightDrag=RightDragEnabled;
        var state=(NavalText.Instance.Culture,touch,World.ViewMode,World.OnDeck,rightDrag);
        if(hintState==state)return;
        hintState=state;
        viewHint.Clear();
        if(touch)
        {
            string text=World.OnDeck?U("Ui.Deck.TouchHint"):bridge
                ?Message("Drag: look around · Pinch: zoom · Hold: ship menu / sea course","ドラッグ：見回す · ピンチ：ズーム · 長押し：艦メニュー／針路","单指拖动环顾 · 双指捏合缩放 · 长按舰船菜单／海面设置航向","單指拖動環顧 · 雙指捏合縮放 · 長按艦船選單／海面設定航向")
                :Message("Tap: select · Drag: pan · Pinch: zoom · Two-finger drag: 3D orbit · Hold: ship menu / sea course","タップ：選択 · ドラッグ：移動 · ピンチ：ズーム · 2本指：3D回転 · 長押し：命令","轻点选择 · 单指拖动平移 · 双指捏合缩放／拖动环绕3D · 长按舰船菜单／海面设置航向","輕點選擇 · 單指拖動平移 · 雙指捏合縮放／拖動環繞3D · 長按艦船選單／海面設定航向");
            var label=Text(text,"hint-text");
            label.pickingMode=PickingMode.Ignore;
            viewHint.Add(label);
            return;
        }

        void Hint(string mouse,string label,string detail,string key=null)
        {
            var item=new VisualElement{tooltip=detail};
            item.AddToClassList("hint-action");
            if(key!=null)item.Add(Text(key,"hint-key"));
            if(mouse!=null)
            {
                if(key!=null)item.Add(Text("+","hint-plus"));
                AddMouseIcons(item,mouse);
            }
            item.Add(Text(label,"hint-label"));
            viewHint.Add(item);
            tooltips.AttachTooltip(item);
        }

        void CourseHint()=>Hint("right",Message("Sea → Set course","海面 → 針路設定","空海面 → 设置航向","空海面 → 設定航向"),
            Message("Right-click open water to set course","何もない海面を右クリックして針路を設定","右键点击空海面设置航向","右鍵點擊空海面設定航向"));
        void PointHint()=>Hint("right",L("PointMenu"),L("PointMenuHint"),"Ctrl");
        void ZoomHint()=>Hint("scroll",Message("Zoom","ズーム","缩放","縮放")+" (R/F)",
            Message("Scroll to zoom, or press R to zoom in and F to zoom out","ホイールでズーム。Rで拡大、Fで縮小","滚轮缩放，R 放大，F 缩小","滾輪縮放，R 放大，F 縮小"));
        string look=Message("Drag to look","ドラッグで見回す","拖动环顾","拖動環顧");
        if(World.OnDeck)
        {
            Hint(null,U("Ui.Deck.Run"),U("Ui.Deck.RunHint"),"WASD");
            Hint(null,U("Ui.Deck.Pose"),U("Ui.Deck.PoseHint"),"0–4");
            Hint("left",Message("Turn character","人物を回転","旋转人物","旋轉人物"),
                Message("Left-drag horizontally to turn your character","左ドラッグで人物の向きを変える","按住左键水平拖动，转动人物","按住左鍵水平拖動，轉動人物"));
            CourseHint();
            PointHint();
            Hint("middle",look,U("Ui.Deck.LookHint"));
            ZoomHint();
            Hint(null,U("Ui.Deck.Back"),U("Ui.Deck.Return"),"Esc");
            return;
        }

        if(bridge)
            Hint("left",Message("Select target","目標を選択","选择目标","選擇目標"),
                Message("Left-click a ship to select a target","艦を左クリックして目標を選択","左键点击舰只选择目标","左鍵點擊艦隻選擇目標"));
        else
            Hint("left",Message("Select","選択","选择","選擇"),
                Message("Left-click to select","左クリックで選択","左键点击选择单位","左鍵點擊選擇單位"));
        Hint("right",Message("Ship → Menu","艦 → メニュー","舰只 → 菜单","艦隻 → 選單"),
            Message("Right-click the selected unit, another friendly unit, or an enemy unit to open its menu",
                "選択中のユニット、他の味方ユニット、敵ユニットを右クリックすると、それぞれのメニューが開きます",
                "点击当前选择的单位，其他友军单位以及敌军单位打开对应的菜单",
                "點擊目前選取的單位、其他友軍單位或敵軍單位，開啟對應的選單"));
        if(bridge)Hint("middle",look,U(rightDrag?"Ui.Deck.LookHint":"Ui.Bridge.LookHint"));
        else
        {
            CourseHint();
            Hint("middle",Message("Pan","移動","平移","平移")+" (WASD)",
                U(rightDrag?"Ui.Tutorial.Pan":"Ui.Tutorial.Pan.Middle"));
            Hint("middle",Message("Orbit","回転","旋转","旋轉")+(World.ViewMode=="3D"?" (Q/E · T/G)":" (Q/E)"),
                U(rightDrag?"Ui.Tutorial.Orbit":"Ui.Tutorial.Orbit.Middle"),"Shift");
        }
        PointHint();
        ZoomHint();
        Hint(null,Message("Pause","一時停止","暂停","暫停"),
            Message("Press Space to pause or resume","スペースキーで一時停止／再開","按空格键暂停或继续","按空白鍵暫停或繼續"),Message("Space","Space","空格","空白"));
    }

    (bool shown,int mode,float size) previewLayout;
    void UpdateHudPreview()
    {
        if(previewMode==null)return;
        RefreshTouchControls();
        UpdateMapReference();
        RefreshViewHint();
        bool show=SelectedShip!=null&&!IsSelectedContact&&previewMode.index!=2;
        float size=HudPreviewSize();
        if(previewLayout!=(show,previewMode.index,size))
        {
            previewLayout=(show,previewMode.index,size);
            previewSquare.style.display=show?DisplayStyle.Flex:DisplayStyle.None;
            previewMode.style.bottom=show?size-24:0;
            previewSquare.style.width=size;
            previewSquare.style.height=size;
            if(show && previewMode.index==1)
            {
                vesselImage.style.rotate=new Rotate(0);
                vesselImage.style.width=Length.Percent(100);
                vesselImage.style.height=Length.Percent(100);
                vesselImage.style.left=0;
                vesselImage.style.top=0;
            }
        }
        UpdateLeaderPreview(show,size);
        if(!show){World.HideShipPreview();return;}
        var image=vesselImage;
        if(previewMode.index==1)
        {
            image.image=World.UpdateShipPreview(SelectedShip);return;
        }
        World.HideShipPreview();
        if(previewShip!=SelectedShip.objectId||Time.unscaledTime>=nextPlanUpdate)
        {
            var key=SelectedShip.objectId+"|"+ShipDetailRenderer.BuildDirectionSignature(SelectedShip)+"|"+SelectedShip.mapState;
            if(planSignature!=key||vesselPlan==null){planSignature=key;if(vesselPlan!=null)Destroy(vesselPlan);vesselPlan=ShipDetailRenderer.RenderBitmap(SelectedShip);}
            previewShip=SelectedShip.objectId;nextPlanUpdate=Time.unscaledTime+.5f;
        }
        image.image=vesselPlan;if(vesselPlan==null)return;
        float scale=(size-24)/Mathf.Sqrt(vesselPlan.width*vesselPlan.width+vesselPlan.height*vesselPlan.height);
        float width=vesselPlan.width*scale,height=vesselPlan.height*scale;
        image.style.width=width;image.style.height=height;image.style.left=(size-width)/2;image.style.top=(size-height)/2;
        image.style.rotate=new Rotate(World.DisplayHeading(SelectedShip)-90);
    }

    void UpdateMapReference()
    {
        var state=Session?.GameState?.scenarioState;
        var strings=NavalText.Instance;
        if(state!=null && displayedConditions!=(state.visibility,state.seaStateBeaufort,strings.Culture))
        {
            var visibility=strings.GetEnum(state.visibility);
            // The scenario descriptions append a code and percentage after the name.
            int details=visibility.IndexOf(" (Code",StringComparison.Ordinal);
            if(details>=0)visibility=visibility.Substring(0,details);
            mapConditions.text=strings.Get("Visibility: {0}",visibility)+"\n"+
                strings.Get("Sea State (Beaufort): {0}",state.seaStateBeaufort);
            displayedConditions=(state.visibility,state.seaStateBeaufort,strings.Culture);
        }
        string range="";
        if(mapHover.HasValue && !modal && SelectedShip!=null && World.SeaPoint(PanelToScreen(mapHover.Value),out var point))
        {
            var origin=World.Unproject(World.DisplayPosition(SelectedShip));
            GeographicLib.Geodesic.WGS84.Inverse(origin.LatDeg,origin.LonDeg,point.LatDeg,point.LonDeg,out var metersToCursor,out _,out _);
            double yards=metersToCursor/.9144;
            range=yards<=35000?$"↔ {yards:N0} yd":$"↔ {metersToCursor/1852:0.0} nmi";
        }
        cursorRange.text=range;
        var camera=World.ViewCamera;
        mapNorth.style.rotate=new Rotate(-camera.transform.eulerAngles.y);
        var center=new Vector2(Screen.width*.5f,Screen.height*.5f);
        if(World.ViewMode=="Bridge" || !World.SeaPoint(center,out var a) || !World.SeaPoint(center+Vector2.right*100,out var b))
        {
            mapScale.style.display=DisplayStyle.None;
            return;
        }
        mapScale.style.display=DisplayStyle.Flex;
        float meters=Vector3.Distance(World.Project(a.LatDeg,a.LonDeg),World.Project(b.LatDeg,b.LonDeg));
        if(meters<=0)return;
        bool nautical=meters>=1852;
        float metersPerUnit=nautical?1852:.9144f;
        float units=meters/metersPerUnit;
        float unit=Mathf.Pow(10,Mathf.Floor(Mathf.Log10(units))),n=units/unit;
        float value=(n>=5?5:n>=2?2:1)*unit;
        float panelRatio=RuntimePanelUtils.ScreenToPanel(root.panel,new Vector2(100,0)).x-RuntimePanelUtils.ScreenToPanel(root.panel,Vector2.zero).x;
        mapScale.style.width=panelRatio*value*metersPerUnit/meters;
        mapScaleText.text=nautical?$"{value:0.#} nmi":$"{value:0.#} yd";
    }
}
}
