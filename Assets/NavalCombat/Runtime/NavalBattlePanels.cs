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
        audioPlayer.MusicVolume=PlayerPrefs.GetFloat("Naval.MusicVolume",.14f);audioPlayer.EffectsVolume=PlayerPrefs.GetFloat("Naval.EffectsVolume",.3f);
        SetupNativeControls();
        SetupCatalogFilter();
        var wars=Q<DropdownField>("warFilter");wars.choices=new(){U("Ui.Archive.AllWars"),U("Ui.Archive.SJ"),U("Ui.Archive.RJ"),U("Ui.Archive.BR"),Message("First World War","第一次世界大戦","第一次世界大战","第一次世界大戰")};wars.SetValueWithoutNotify(wars.choices[0]);wars.RegisterValueChangedCallback(_=>Filter());
        var history=Q<DropdownField>("historyFilter");history.choices=new(){U("Ui.Archive.AllTypes"),U("Ui.Archive.Historical"),U("Ui.Archive.NonHistorical")};history.SetValueWithoutNotify(history.choices[0]);history.RegisterValueChangedCallback(_=>Filter());
        fogOfWar=PlayerPrefs.GetInt("Naval.FogOfWar",0)!=0;
        debugMode=PlayerPrefs.GetInt("Naval.DebugMode",0)!=0;
        Q<Label>("archiveSystemLanguage").text=$"Application.systemLanguage: {UnityEngine.Application.systemLanguage}";
        Q<Label>("archiveSystemLanguage").EnableInClassList("hidden",!debugMode);
        var heading=Q<Slider>("headingSlider");var speed=Q<Slider>("speedSlider");
        heading.RegisterValueChangedCallback(e=>{if(!refreshing&&CanManeuver())Tactical(()=>Session.SetDesiredHeading(SelectedShip.objectId,e.newValue));});
        speed.RegisterValueChangedCallback(e=>{if(!refreshing&&CanManeuver())Tactical(()=>Session.SetDesiredSpeed(SelectedShip.objectId,e.newValue));});
        Q<FloatField>("heading").isDelayed=true;Q<FloatField>("speed").isDelayed=true;
        Q<FloatField>("heading").RegisterValueChangedCallback(e=>{if(!refreshing&&CanManeuver())Tactical(()=>Session.SetDesiredHeading(SelectedShip.objectId,e.newValue));});
        Q<FloatField>("speed").RegisterValueChangedCallback(e=>{if(!refreshing&&CanManeuver())Tactical(()=>Session.SetDesiredSpeed(SelectedShip.objectId,e.newValue));});
        Click("bridgeExit",()=>World.SetMode("Chart"));Click("bridgeAhead",World.BridgeAhead);
        Q<Toggle>("bridgeLock").RegisterValueChangedCallback(e=>World.BridgeLock=e.newValue);
        Q<Toggle>("bridgeLabels").RegisterValueChangedCallback(e=>World.BridgeLabels=e.newValue);
        Q<FloatField>("bridgeHeight").RegisterValueChangedCallback(e=>World.BridgeHeight=Mathf.Clamp(e.newValue,0,30));
        Click("resetView",World.ResetView);Click("zoomIn",()=>World.Zoom(1));Click("zoomOut",()=>World.Zoom(-1));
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
        PlayerPrefs.SetFloat("Naval.MusicVolume",audioPlayer.MusicVolume);PlayerPrefs.SetFloat("Naval.EffectsVolume",audioPlayer.EffectsVolume);PlayerPrefs.Save();
    }
    bool CanManeuver()=>SelectedShip!=null&&Session?.Phase==BattlePhase.Running&&Session.IsPlayerShip(SelectedShip)&&SelectedShip.mapState==MapState.Deployed&&SelectedShip.operationalState==ShipOperationalState.Operational&&!SelectedShip.IsLandBattery();
    bool MatchesFilters(ScenarioCatalogEntry s)
    {
        int war=Q<DropdownField>("warFilter").index,history=Q<DropdownField>("historyFilter").index;
        return (s.IsTutorial?debugMode:MatchesRecommendation(s)) && (war<=0||s.WarCode==new[]{"","SJ","RJ","BR","WW"}[war])&&(history<=0||s.HistoryCode==new[]{"","H","S"}[history]);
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
            Q<Button>("bridge").EnableInClassList("command-selected",displayedViewMode=="Bridge");
        }
        bool details=Time.unscaledTime>=nextPanelRefresh;
        RefreshInspector(details);
        if(!details)return;
        nextPanelRefresh=Time.unscaledTime+1;
        RefreshBattleTable();
    }
    // Selection changes bypass both timers without postponing the next battle log update.
    void RefreshInspector(bool details)
    {
        bool showShip=SelectedShip!=null && !IsSelectedContact;
        Q<VisualElement>("maneuverOrders").EnableInClassList("hidden",!showShip);
        if(showShip)
        {
            // Changing slider limits can dispatch a value change for the previous ship.
            var wasRefreshing=refreshing;refreshing=true;
            try
            {
                Q<VisualElement>("maneuverOrders").SetEnabled(CanManeuver());
                Q<Slider>("headingSlider").SetValueWithoutNotify((float)SelectedShip.desiredHeadingDeg);
                var speed=Q<Slider>("speedSlider");
                speed.lowValue=(float)MinimumOrderSpeed;
                speed.highValue=(float)Math.Max(MinimumOrderSpeed+.1,MaximumOrderSpeed);
                speed.SetValueWithoutNotify((float)SelectedShip.desiredSpeedKnots);
            }
            finally{refreshing=wasRefreshing;}
            Q<Label>("currentManeuver").text=CurrentManeuverSummary;
        }
        var damage=Q<ProgressBar>("damageBar");
        damage.value=showShip?(float)DamagePercent:0;
        damage.title=showShip?$"{DamagePercent:0.0}%":"";
        if(!details)return;
        if(!IsSelectedContact){RebuildSelectedDamageStatus();RebuildSelectedWeaponStatuses();}
        var alerts=Q<Label>("damageAlerts");
        alerts.EnableInClassList("validation-error",showShip && DamageAlerts.Count>0);
        alerts.text=!showShip?"":DamageAlerts.Count>0?string.Join("\n",DamageAlerts.Select(a=>a.Text)):L("NoImmediateCriticalCondition");
        RefreshInspectorSummary();
        RefreshStatusRows();
    }
}
}
