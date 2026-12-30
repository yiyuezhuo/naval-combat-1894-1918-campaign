using CoreUtils;
using NavalCombat.Application;
using NavalCombat.Avalonia.Services;
using NavalCombat.Avalonia.Resources;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    bool hideHudLeaderPortrait;
    bool debugMode;
    bool fogOfWar;
    string planSignature;
    Texture2D vesselPlan;
    ShipNamePrefixMode shipNamePrefix;
    bool trimShipSuffix;
    int shipLabelMode;
    bool hideSmallShipLabels;
    float shipLabelMinPixels=1.7f;
    float nextPanelRefresh;
    void SetupPanels()
    {
        hideHudLeaderPortrait=PlayerPrefs.GetInt("Naval.HideHudLeaderPortrait",0)!=0;
        cardSort=PlayerPrefs.GetInt("Naval.OfficerCardSort",0)==(int)OfficerCardSort.OrderOfBattle
            ?OfficerCardSort.OrderOfBattle:OfficerCardSort.Tonnage;
        shipNamePrefix=(ShipNamePrefixMode)PlayerPrefs.GetInt("Naval.NamePrefix",(int)ShipNamePrefixMode.Extended);trimShipSuffix=PlayerPrefs.GetInt("Naval.TrimName",1)!=0;
        shipLabelMode=Mathf.Clamp(PlayerPrefs.GetInt("Naval.LabelMode",1),0,3);
        hideSmallShipLabels=PlayerPrefs.GetInt("Naval.HideSmallLabels",0)!=0;
        shipLabelMinPixels=Mathf.Max(0,PlayerPrefs.GetFloat("Naval.LabelMinPixels",1.7f));
        World.SceneStyle=PlayerPrefs.GetInt("Naval.SceneStyle",0);World.ProjectileMode=(NavalCombat.Avalonia.Services.GunneryVisualMode)PlayerPrefs.GetInt("Naval.Projectiles",2);
        audioPlayer.EffectsVolume=PlayerPrefs.GetFloat("Naval.EffectsVolume",.3f);
        SetupNativeControls();
        SetupCatalogFilter();
        var wars=Q<DropdownField>("warFilter");wars.choices=WarFilterChoices();wars.SetValueWithoutNotify(wars.choices[0]);wars.RegisterValueChangedCallback(_=>Filter());
        var history=Q<DropdownField>("historyFilter");history.choices=new(){U("Ui.Archive.AllTypes"),U("Ui.Archive.Historical"),U("Ui.Archive.NonHistorical")};history.SetValueWithoutNotify(history.choices[0]);history.RegisterValueChangedCallback(_=>Filter());
        fogOfWar=PlayerPrefs.GetInt("Naval.FogOfWar",0)!=0;
        debugMode=PlayerPrefs.GetInt("Naval.DebugMode",0)!=0;
        Q<Label>("archiveSystemLanguage").text=$"Application.systemLanguage: {UnityEngine.Application.systemLanguage}";
        Q<Label>("archiveSystemLanguage").EnableInClassList("hidden",!debugMode);
        BindOrder(headingField,headingSlider,(id,value)=>Session.SetDesiredHeading(id,value));
        BindOrder(speedField,speedSlider,(id,value)=>Session.SetDesiredSpeed(id,value));
        Click("bridgeExit",()=>World.SetMode("Chart"));Click("bridgeAhead",World.BridgeAhead);
        Q<Toggle>("bridgeLock").RegisterValueChangedCallback(e=>World.BridgeLock=e.newValue);
        Q<Toggle>("bridgeLabels").RegisterValueChangedCallback(e=>World.BridgeLabels=e.newValue);
        Q<FloatField>("bridgeHeight").RegisterValueChangedCallback(e=>World.BridgeHeight=Mathf.Clamp(e.newValue,0,30));
        Click("resetView",World.ResetView);Click("zoomIn",()=>World.Zoom(1));Click("zoomOut",()=>World.Zoom(-1));
    }
    (FloatField field, ShipLog ship) pendingOrder;

    void FinishOrderEdit()
    {
        if(root.focusController?.focusedElement is not FloatField field ||
            !maneuverOrders.Contains(field) || pendingOrder.field==field)return;

        // Map selection runs inside PointerDown. Blur and its change event can be
        // queued until after Select has switched ships and refreshed the inspector.
        var previous=field.value;
        field.Blur();
        if(root.focusController.focusedElement!=field)return;
        pendingOrder=(field,SelectedShip);
        field.RegisterCallbackOnce<BlurEvent>(_=>
        {
            // FloatField has parsed the text now. Only a changed value will
            // send a ChangeEvent to finish the refresh.
            if(pendingOrder.field!=field || !field.value.Equals(previous))return;
            pendingOrder=default;
            RefreshSelection(false);
        });
    }

    void BindOrder(FloatField field, Slider slider, Action<string,float> issue)
    {
        field.isDelayed=true;
        void Apply(BaseField<float> control, ChangeEvent<float> e)
        {
            // A queued change can arrive after the control has been refreshed for another ship.
            if(refreshing || e.target!=control || !control.value.Equals(e.newValue))return;
            var ship=SelectedShip;
            if(control==pendingOrder.field)
            {
                ship=pendingOrder.ship;
                pendingOrder=default;
            }
            if(!CanManeuver(ship))return;
            Tactical(()=>issue(ship.objectId,e.newValue));
        }
        slider.RegisterValueChangedCallback(e=>Apply(slider,e));
        field.RegisterValueChangedCallback(e=>Apply(field,e));
    }
    void SaveDisplaySettings()
    {
        PlayerPrefs.SetInt("Naval.HideHudLeaderPortrait",hideHudLeaderPortrait?1:0);
        PlayerPrefs.SetInt(NavalLeaderPortraitCache.LowQualityPreference,cardPortraits.LowQuality?1:0);
        PlayerPrefs.SetInt("Naval.OfficerCardSort",(int)cardSort);
        PlayerPrefs.SetInt("Naval.FogOfWar",fogOfWar?1:0);
        PlayerPrefs.SetInt("Naval.DebugMode",debugMode?1:0);
        PlayerPrefs.SetInt("Naval.LabelMode",shipLabelMode);PlayerPrefs.SetInt("Naval.HideSmallLabels",hideSmallShipLabels?1:0);PlayerPrefs.SetFloat("Naval.LabelMinPixels",shipLabelMinPixels);
        PlayerPrefs.SetInt("Naval.NamePrefix",(int)shipNamePrefix);PlayerPrefs.SetInt("Naval.TrimName",trimShipSuffix?1:0);
        PlayerPrefs.SetInt("Naval.SceneStyle",World.SceneStyle);PlayerPrefs.SetInt("Naval.Projectiles",(int)World.ProjectileMode);
        PlayerPrefs.SetFloat("Naval.EffectsVolume",audioPlayer.EffectsVolume);PlayerPrefs.Save();
    }
    bool CanManeuver(ShipLog ship)=>ship!=null&&Session?.Phase==BattlePhase.Running&&Session.IsPlayerShip(ship)&&ship.mapState==MapState.Deployed&&ship.operationalState==ShipOperationalState.Operational&&!ship.IsLandBattery();
    bool MatchesFilters(ScenarioCatalogEntry s)
    {
        int war=Q<DropdownField>("warFilter").index,history=Q<DropdownField>("historyFilter").index;
        return (s.IsTutorial?debugMode:MatchesRecommendation(s)) && (war<=0||s.WarCode==ScenarioCatalogEntry.WarCodes[war-1])&&(history<=0||s.HistoryCode==new[]{"","H","S"}[history]);
    }
    string displayedViewMode;
    void RefreshPanels()
    {
        if(Session==null)return;
        if(displayedViewMode!=World.ViewMode)
        {
            displayedViewMode=World.ViewMode;
            Q<VisualElement>("bridgeControls").EnableInClassList("hidden",displayedViewMode!="Bridge");
            Q<Button>("chart").EnableInClassList("command-selected",displayedViewMode=="Chart");
            Q<Button>("threeD").EnableInClassList("command-selected",displayedViewMode=="3D");
            bridgeButton.EnableInClassList("command-selected",displayedViewMode=="Bridge");
        }
        bool details=Time.unscaledTime>=nextPanelRefresh;
        RefreshInspector(details);
        if(!details)return;
        nextPanelRefresh=Time.unscaledTime+1;
        RefreshBattleTable();
    }
    Button divisionOrderButton;

    void OpenDivisionOrders()
    {
        var leader=SelectedShip;
        if(!Session.CanOrderTorpedoDivision(leader))return;
        var menu=new GenericDropdownMenu();
        var state=leader.torpedoManeuver;
        foreach(TorpedoMission mission in Enum.GetValues(typeof(TorpedoMission)))
            menu.AddItem(L("DivisionMission")+" · "+NavalCombatStrings.EnumLabel(mission),
                (state?.mission??TorpedoMission.Automatic)==mission,
                ()=>Tactical(()=>ChangeDivisionMission(leader,mission)));
        if(state?.mission==TorpedoMission.IndependentAttack)
        {
            menu.AddItem(L("RepeatAttack"),state.repeatAttack,
                ()=>Tactical(()=>ChangeDivisionMission(leader,state.mission,repeat:!state.repeatAttack)));
            menu.AddItem(L("ClearRaidPoints"),false,
                ()=>Tactical(()=>ChangeDivisionMission(leader,state.mission,clear:true)));
        }
        menu.AddSeparator("");
        foreach(TorpedoManeuverOrder order in Enum.GetValues(typeof(TorpedoManeuverOrder)))
            menu.AddItem(NavalCombatStrings.EnumLabel(order),leader.torpedoManeuver?.order==order,
                ()=>Tactical(()=>IssueDivisionOrder(leader,order)));
        menu.DropDown(divisionOrderButton.worldBound,divisionOrderButton,true);
    }

    // Selection changes bypass both timers without postponing the next battle log update.
    void RefreshInspector(bool details)
    {
        bool showShip=SelectedShip!=null && !IsSelectedContact;
        maneuverOrders.EnableInClassList("hidden",!showShip);
        if(showShip)
        {
            var wasRefreshing=refreshing;refreshing=true;
            try
            {
                maneuverOrders.SetEnabled(CanManeuver(SelectedShip));
                headingSlider.SetValueWithoutNotify((float)SelectedShip.desiredHeadingDeg);
                var min=MinimumOrderSpeed;
                var max=(float)Math.Max(min+.1,MaximumOrderSpeed);
                // Both ranges include zero. Avoid queuing a clamp event when narrowing either limit.
                if(speedSlider.value<(float)min || speedSlider.value>max)speedSlider.SetValueWithoutNotify(0);
                speedSlider.lowValue=(float)min;
                speedSlider.highValue=max;
                speedSlider.SetValueWithoutNotify((float)SelectedShip.desiredSpeedKnots);
            }
            finally{refreshing=wasRefreshing;}
            currentManeuver.text=CurrentManeuverSummary;
            bool showDivision=CanManeuver(SelectedShip) && SelectedShip.IsManeuverLeader() &&
                Session.CanOrderTorpedoDivision(SelectedShip);
            divisionOrderButton.EnableInClassList("hidden",!showDivision);
            if(showDivision)
            {
                var state=SelectedShip.torpedoManeuver;
                divisionOrderButton.text=state==null ? L("DestroyerOrders")+" ▾" :
                    $"{NavalCombatStrings.EnumLabel(state.order)} · {NavalCombatStrings.EnumLabel(state.mode)} ▾";
                divisionOrderButton.tooltip=state==null ? L("DestroyerOrders") :
                    L("DivisionMission")+" · "+NavalCombatStrings.EnumLabel(state.EffectiveMission)+"\n"+L("RaidPointHint");
            }
        }
        damageBar.value=showShip?(float)DamagePercent:0;
        damageBar.title=showShip?$"{DamagePercent:0.0}%":"";
        if(!details)return;
        if(!IsSelectedContact){RebuildSelectedDamageStatus();RebuildSelectedWeaponStatuses();}
        damageAlerts.EnableInClassList("validation-error",showShip && DamageAlerts.Count>0);
        damageAlerts.text=!showShip?"":DamageAlerts.Count>0?string.Join("\n",DamageAlerts.Select(a=>a.Text)):L("NoImmediateCriticalCondition");
        RefreshInspectorSummary();
        RefreshStatusRows();
    }
}
}
