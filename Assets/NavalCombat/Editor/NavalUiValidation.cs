using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NavalCombat.Application;
using NavalCombat.Avalonia.Resources;
using NavalCombat.Avalonia.ViewModels;
using NavalCombat.Unity;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity.Editor
{
public static class NavalUiValidation
{
    public static async Task<string> RunFormationTutorial()
    {
        var game=UnityEngine.Object.FindAnyObjectByType<NavalGame>();
        if(game==null || !game.Ready)throw new InvalidOperationException("Open the naval scene in Play mode first.");
        var root=game.GetComponent<UIDocument>().rootVisualElement;
        await game.OpenScenarioAsync(NavalGame.MediumTutorialScenario);
        var session=game.Session;
        var state=session.GameState;
        var ships=state.shipLogs;
        var mikasa=ships[0];var tail=ships[3];var leader=ships[4];var enemy=ships[8];
        void Check(bool ok,string message)
        {
            if(!ok)throw new Exception(message+" | "+root.Q<Label>("tutorialPrompt")?.text+" "+game.LastError);
        }
        void Submit(Button b)
        {
            Check(b?.enabledInHierarchy==true,"Missing or disabled tutorial control "+b?.name);
            b.Focus();using var evt=NavigationSubmitEvent.GetPooled();b.SendEvent(evt);
        }
        void Click(string id)=>Submit(root.Q<Button>(id));
        async Task Step(int index)
        {
            var count=root.Q<Label>("tutorialCount");
            for(int i=0;i<40 && !count.text.EndsWith($" {index} / 16");i++)await Task.Delay(25);
            Check(count.text.EndsWith($" {index} / 16"),"Expected step "+index+", got "+count.text);
            await Task.Delay(75);
        }
        async Task Sail(int index,bool twoMinutes=false)
        {
            var start=state.scenarioState.dateTime;
            Check(session.Speed==SimulationSpeed.Paused,"Expected automatic pause at step "+index);
            var camera=game.World.ViewCamera.transform;
            var origin=camera.position;
            session.TogglePause();
            Check(session.Speed==SimulationSpeed.Maximum,"Expected 60x on resume");
            for(int i=0;i<1000 && session.Speed!=SimulationSpeed.Paused;i++)
            {
                Check(!game.World.Follow && Mathf.Abs(Mathf.DeltaAngle(camera.eulerAngles.y,0))<.1f &&
                    Vector3.Distance(camera.position,origin)<.01f,"Camera moved during step "+index);
                await Task.Delay(25);
            }
            Check(session.Speed==SimulationSpeed.Paused && session.Phase==BattlePhase.Running &&
                !session.AwaitingEndDecision,"Maneuver timed out at step "+index);
            if(twoMinutes)Check((state.scenarioState.dateTime-start).TotalSeconds==120,"Expected two minutes");
            if(index<16)await Step(index+1);
        }
        void Menu(ShipLog ship)=>game.ShowTacticalMenu(ship,new Vector2(450,220));
        void Apply()
        {
            Check(root.Q("tutorialOrderHint")!=null,"Missing formation instructions");
            Submit(root.Q("modalActions").Query<Button>().ToList().Last());
        }
        void SetMarkedCourse()
        {
            var viewport=root.Q("viewport");
            var marker=root.Q("tutorialTarget");
            Check(marker.resolvedStyle.display==DisplayStyle.Flex,"Course marker hidden");
            var mouse=new Event{type=EventType.MouseDown,button=1,mousePosition=marker.worldBound.center,clickCount=1};
            using(var down=PointerDownEvent.GetPooled(mouse)){down.target=viewport;viewport.SendEvent(down);}
            mouse.type=EventType.MouseUp;
            using(var up=PointerUpEvent.GetPooled(mouse)){up.target=viewport;viewport.SendEvent(up);}
        }

        await Step(1);
        Check(state.shipLogsOnMap.Count()==4 && state.shipLogsOnMap.Last()==tail,"Expected only four battleships");
        await Sail(1,true);
        Menu(mikasa);Click("contextRelativeFormation");
        root.Q<Toggle>("orderAbsolute").value=true;Apply();
        await Step(3);SetMarkedCourse();await Step(4);await Sail(4);
        Check(ships.Take(4).All(s=>MeasureUtils.GetPositiveAngleDifference(s.headingDeg,160)<5),"Incomplete turn together");
        Menu(mikasa);Click("contextReverse");await Step(6);
        Check(tail.GetControlRoot()==tail && mikasa.GetControlRoot()==tail,"Control chain did not reverse");
        game.Select(tail);await Task.Delay(100);SetMarkedCourse();await Step(7);
        Check(MeasureUtils.GetPositiveAngleDifference(tail.desiredHeadingDeg,70)<3,"Expected Shikishima to turn left to 070");
        Menu(tail);Click("contextFollowFormation");Apply();
        await Step(8);await Sail(8);
        Check(ships.Take(4).All(s=>s.GetControlRoot()==tail) &&
            MeasureUtils.GetPositiveAngleDifference(tail.headingDeg,70)<5,"Shikishima did not lead the reversed column");
        Check(state.shipLogsOnMap.Count()==8 && leader.IsManeuverLeader() && !enemy.IsOnMap(),"Destroyer deployment");
        await Sail(9,true);
        game.Select(leader);Menu(tail);Click("contextAdvanced");Click("contextAdvancedRelative");
        Click("orderUseCurrent");Apply();await Step(11);
        Check(leader.relativeToTarget==tail && !leader.relativeToAbsolute,"Relative station missing");
        game.Select(tail);await Task.Delay(100);SetMarkedCourse();await Step(12);await Sail(12);
        Check(ships.Take(4).All(s=>s.GetControlRoot()==tail) &&
            MeasureUtils.GetPositiveAngleDifference(tail.desiredHeadingDeg,120)<3,"Column did not turn with Shikishima");
        game.Select(leader);Menu(tail);Click("contextScreen");await Step(14);
        Check(leader.screenTarget==tail && !enemy.IsOnMap(),"Screening order missing");
        await Sail(14,true);
        Check(state.shipLogsOnMap.Count()==9 && session.CanDisplay(enemy),"Enemy did not appear");
        Check(!state.scenarioState.disableFirstRemainOneOperationalFleetPrompt,"Battle conclusion still disabled after Sevastopol arrived");
        Menu(enemy);Click("contextOrderDivisionAttack");await Step(16);
        Check(leader.TorpedoPlan?.orderedTargetId==enemy.objectId,"Attack has the wrong target");
        int launches=0;
        void CountShots(IReadOnlyList<TorpedoLaunchedEvent> shots,SimulationSpeed speed) =>
            launches+=shots.Count(shot=>ships.Skip(4).Take(4).Any(s=>s.objectId==shot.ShooterId));
        session.TorpedoesLaunched+=CountShots;
        try { await Sail(16); }
        finally { session.TorpedoesLaunched-=CountShots; }
        Check(launches>0 && root.Q("tutorialFinish").resolvedStyle.display==DisplayStyle.Flex,"No destroyer salvo or completion panel");
        return $"PASS: all 16 steps at 60x, north-up camera, {launches} torpedoes launched";
    }

    public static async Task<string> RunNative()
    {
        var game=UnityEngine.Object.FindAnyObjectByType<NavalGame>();
        while(!game.Ready)await Task.Delay(50);
        var root=game.GetComponent<UIDocument>().rootVisualElement;var results=new List<string>();
        void Check(bool ok,string message){if(!ok)throw new Exception(message);results.Add(message);}
        void Invoke(string name,params object[] args)=>typeof(NavalGame).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,args);
        void Click(Button button){button.Focus();using var evt=NavigationSubmitEvent.GetPooled();button.SendEvent(evt);}
        Invoke("ClearDialogs",false);
        if(game.CurrentScreen=="archive")
        {
            var catalog=NavalScenarioCatalog.Load();
            var image=root.Q<Image>("scenarioBackground");
            var view=root.Q<Button>("viewScenarioImage");
            void Preview(string file)=>Invoke("Preview",catalog.Single(e=>e.FileName==file+".scen.xml"));
            Preview("RJH - Battle of Ulsan");
            Preview("FBH - The Battle of Lemnos");
            for(int i=0;i<200 && (image.image==null || view.resolvedStyle.display==DisplayStyle.None);i++)await Task.Delay(25);
            Check(image.image?.name=="Lemnos1913.jpg" && view.resolvedStyle.display==DisplayStyle.Flex,"Only the last requested scenario background is displayed");
            Check(root.Q<MarkdownRenderer>("scenarioMarkdown").Query<Label>().ToList().Any(l=>l.text.Contains("BG:") && l.text.Contains("<link=")),
                "Scenario background attribution is a clickable link");
            var schedule=root.Q<MarkdownRenderer>("scenarioMarkdown").value;
            Check(schedule.Contains("1913-01-18 08:00:00 +02:00") && schedule.Contains("1913-01-18 14:42:00 +02:00"),
                "Scenario preview includes the local start and end of a timed battle");
            Click(view);await Task.Delay(50);
            var full=root.Q<Image>("scenarioImageFull");
            Check(!root.Q("modal").ClassListContains("hidden") && full?.image==image.image && full.scaleMode==ScaleMode.ScaleToFit,
                "The full chart is available without cropping");
            Invoke("CloseDialog");
            Check(full.image==null,"The closed chart releases its texture");
            Preview("SJS - Manual Single Ship Duel");
            for(int i=0;i<200 && root.Q<MarkdownRenderer>("scenarioMarkdown").value=="";i++)await Task.Delay(25);
            Check(image.image==null && view.ClassListContains("hidden"),"Scenarios without pictures clear the previous background");
            Preview("TT - Tutorial 1 - Single Ship");
            var preview=root.Q<MarkdownRenderer>("scenarioMarkdown");
            for(int i=0;i<200 && preview.value=="";i++)await Task.Delay(25);
            Check(preview.value.StartsWith("1894-09-17") && !preview.value.Contains("1895-04-17"),
                "An untimed scenario omits its unused end date");
        }
        await game.OpenScenarioAsync("RJH - Battle of Ulsan.scen.xml");game.StartParticipation(BattleParticipationMode.FleetCommand);game.Session.SetSimulationSpeed(SimulationSpeed.Paused);
        Invoke("ClearDialogs",false);
        // Check before LateUpdate so a per-frame reorder cannot hide a bad insertion order.
        var map=root.Q("viewport");
        var inspector=map.Q(className:"inspector-column");
        var hud=new[]{inspector,map.Q("touchActions"),map.Q("touchToggle"),map.Q("leaderPreview"),map.Q("raidNotice")};
        // Rebuilding the division controls can move the raid prompt above the portrait.
        Check(map.Children().Skip(map.IndexOf(inspector)).ToHashSet().SetEquals(hud) &&
            map.Query<Label>(className:"ship-label").ToList().All(label=>map.IndexOf(label)<map.IndexOf(inspector)),
            "Map labels start below the inspector, touch controls, leader portrait and raid prompt");
        Click(root.Q<Button>("report"));
        var reportPage=root.Q("victoryReport");
        Check(reportPage!=null,"Action report opens in the battle dialog");
        Invoke("ClearDialogs",true);
        Check(reportPage.panel==null && root.Q("modalBody").childCount==0 && root.Q("modalActions").childCount==0,
            "Clearing dialogs detaches the report and its actions");
        Click(root.Q<Button>("fleetDynamic"));await Task.Delay(80);
        var dynamicTree=root.Q<TreeView>("dynamicUnits");
        Check(dynamicTree?.selectedItem is ShipLog,"Dynamic command dialog selects the current ship");
        Check(root.Q<Button>("fleetDoctrine")==null,"Dynamic command dialog has no doctrine action");
        dynamicTree.ExpandAll();
        var shipIndex=Enumerable.Range(0,dynamicTree.viewController.GetItemsCount()).First(i=>
            dynamicTree.GetItemDataForIndex<IShipGroupMember>(i) is ShipLog s && game.Session.IsPlayerShip(s) && s!=dynamicTree.selectedItem);
        dynamicTree.SetSelection(shipIndex);dynamicTree.ScrollToItem(shipIndex);await Task.Delay(80);
        var selectedShip=(ShipLog)dynamicTree.selectedItem;
        var dynamicRow=dynamicTree.GetRootElementForIndex(shipIndex);
        Check(game.Session.SelectedObjectId==selectedShip.objectId && dynamicRow.Q<Label>(className:"fleet-name").text==selectedShip.GetMemberName() &&
            dynamicRow.Q<Label>(className:"fleet-speed").text==$"{selectedShip.speedKnots:0.0} kn","Dynamic rows select ships and display name and speed in separate columns");
        Invoke("CloseDialog");
        Click(root.Q<Button>("fleetOob"));await Task.Delay(80);
        var tree=root.Q<TreeView>("units");
        Check(tree.selectedItem==selectedShip,"Order of battle opens on the current ship");
        Click(root.Q<Button>("fleetDoctrine"));
        var editor=root.Q<ScrollView>("doctrineEditor");
        Check(editor!=null && root.Q<Label>("modalTitle").text.Contains(selectedShip.GetMemberName()),"Doctrine dialog identifies the selected ship");
        var maneuver=editor.Q<DropdownField>();maneuver.index=2;
        Click(root.Q<Button>("applyDoctrine"));
        Check(selectedShip.doctrine.GetManeuverAutomaticType()==AutomaticType.Automatic,"Apply delegates maneuver to AI");
        tree.ExpandAll();var item=tree.GetItemDataForIndex<IShipGroupMember>(0);tree.SetSelection(0);await Task.Delay(50);
        Check(game.Session.SelectedObjectId==item.objectId,"Native TreeView selection updates the battle selection");
        Check(!root.Q<Button>("fleetShipState").enabledSelf,"A formation has no ship state");
        Click(root.Q<Button>("fleetDoctrine"));
        Check(item is ShipGroup && root.Q<Button>("applyDoctrine")!=null,"Fleet command can edit a formation's doctrine");
        Invoke("CloseDialog");Invoke("CloseDialog");
        var target=game.Session.GameState.shipLogs.Last(s=>!game.Session.IsPlayerShip(s));
        game.Select(selectedShip);
        game.ShowTacticalMenu(target,new Vector2(200,200));
        var orderOfBattle=root.Q<Button>("contextOrderOfBattle");
        Check(orderOfBattle!=null && orderOfBattle.parent==root.Q("tacticalContextMenu") && root.Q("contextShow")==null,
            "An inspected target offers Order of Battle & Doctrine directly without an empty Show submenu");
        Click(orderOfBattle);
        await Task.Delay(100);
        tree=root.Q<TreeView>("units");
        var row=tree.GetRootElementForIndex(tree.selectedIndex);
        Check(tree.selectedItem==target && game.Session.SelectedObjectId==target.objectId &&
            row!=null && tree.Q<ScrollView>().contentViewport.worldBound.Overlaps(row.worldBound),"Context menu reveals and selects the target in the order of battle");
        Click(root.Q<Button>("fleetDoctrine"));
        Check(!root.Q<ScrollView>("doctrineEditor").Q<DropdownField>().enabledInHierarchy && root.Q<Button>("applyDoctrine")==null,"Enemy doctrine is read-only");
        Invoke("CloseDialog");Invoke("CloseDialog");
        Check(root.Q<ScrollView>("battleLog").contentContainer.childCount>0,"Combat log shows its HUD summary");
        Invoke("OpenPause");await Task.Delay(50);var dialog=root.Q<VisualElement>(className:"dialog");
        Check(dialog.layout.height<root.layout.height*.6f&&dialog.layout.width<root.layout.width*.6f,"Pause dialog fits its contents instead of filling the screen");Invoke("CloseDialog");
        var own=game.Session.GameState.shipLogsOnMap.First(s=>game.Session.IsPlayerShip(s));game.Select(own);
        var deployed=game.Session.GameState.shipLogsOnMap;
        var enemies=deployed.Where(s=>!game.Session.IsPlayerSideMember(s)).Take(2).ToArray();
        var other=deployed.First(s=>s!=own && game.Session.IsPlayerShip(s) && s.rapidFiringStatus.Count>0);
        var point=new Vector2(200,200);
        game.ShowTacticalMenu(own,point);
        Check(root.Q<Button>("contextAttackDetails")==null,"Friendly ships have no incoming attack menu in fleet command");
        game.ShowTacticalMenu(enemies[0],point);
        Click(root.Q<Button>("contextAttackDetails"));
        Check(root.Q("modalBody").Q<Label>().text==NavalText.Instance.Text("Ui.Shell.AttackDetailsEmpty"),
            "An untargeted enemy has an empty attack report");
        Invoke("CloseDialog");
        var gun=own.batteryStatus.First().mountStatus.First();
        var rapid=other.rapidFiringStatus.First();
        var assignment=new RapidFiringTargettingStatus{targetObjectId=enemies[0].objectId,allocated=2};
        var unrelated=new RapidFiringTargettingStatus{targetObjectId=enemies[1].objectId,allocated=1};
        var previousTarget=gun.firingTargetObjectId;
        try
        {
            gun.firingTargetObjectId=enemies[0].objectId;
            rapid.targettingRecords.Add(assignment);
            rapid.targettingRecords.Add(unrelated);
            game.ShowTacticalMenu(enemies[0],point);
            Click(root.Q<Button>("contextAttackDetails"));
            var attacks=root.Q<ScrollView>("attackDetails");
            var groups=attacks.Query<Foldout>().ToList();
            Check(groups.Count==2 && groups.Any(f=>f.text.StartsWith("B1 ")) && groups.Any(f=>f.text.StartsWith("RF1 ")) &&
                groups.All(f=>f.Q<Label>(className:"attack-score")!=null && f.Q<Label>(className:"prose").text.Contains(enemies[0].GetMemberName())),
                "Attack details group guns from multiple ships and exclude assignments against other targets");
            Check(game.Session.SelectedObjectId==own.objectId && gun.GetFiringTarget()==enemies[0],
                "Inspecting enemy attack details preserves selection and fire orders");
            Invoke("CloseDialog");
        }
        finally
        {
            gun.firingTargetObjectId=previousTarget;
            rapid.targettingRecords.Remove(assignment);
            rapid.targettingRecords.Remove(unrelated);
        }
        game.OpenDossier(new(DossierKind.ShipClass,own.shipClass.objectId,""));await Task.Delay(50);
        Check(root.Q<VisualElement>("modalBody").Q<TabView>()!=null,"Dossier uses a native TabView");
        Check(root.Q<VisualElement>("modalBody").Query<MultiColumnListView>().ToList().Any(t=>t.columns.Count==3),"Armor uses a native multi-column table");
        root.Q<VisualElement>("modalBody").Q<TabView>().selectedTabIndex=1;await Task.Delay(80);
        var armor=root.Q<VisualElement>("modalBody").Q<MultiColumnListView>();var cells=armor.Q<VisualElement>(className:"unity-multi-column-view__row-container").Children().ToList();
        Check(cells.Count==3&&cells[1].layout.x>cells[0].layout.x&&Math.Abs(cells[0].layout.y-cells[2].layout.y)<1,"Multi-column cells align horizontally without overlapping rows");
        var dossierTabs=root.Q<VisualElement>("modalBody").Q<TabView>();
        Check(Enum.GetValues(typeof(CoreUtils.Country)).Cast<CoreUtils.Country>().All(c=>!NavalText.Instance.GetEnum(c).StartsWith("Country.")),"All country names resolve");
        Click(dossierTabs.activeTab.Q<Button>("ArmorTypeHelpButton"));await Task.Delay(100);
        var reference=root.Q<MultiColumnListView>("armorReferenceTable");
        Check(reference?.columns.Count==6 && reference.itemsSource.Count==32,"Armor help lists all SK5 factors and their derivation");
        Check(root.Q<MarkdownRenderer>("armorReferenceIntro").Query<Label>().ToList().Any(l=>l.text.Contains("<link=")),"Armor help links to Okun's reference");
        Invoke("CloseDialog");await Task.Delay(60);
        Check(root.Q<VisualElement>("modalBody").Q<TabView>()==dossierTabs && dossierTabs.selectedTabIndex==1,"Closing armor help restores the protection tab");
        Invoke("CloseDialog");
        Check(dossierTabs.panel==null && root.Q("modalBody").childCount==0 && root.Q("modalActions").childCount==0,
            "Closing the last dialog detaches the dossier and its actions");
        var classes=game.Session.GameState.shipClasses;
        var battery=classes.SelectMany(c=>c.batteryRecords).First(b=>b.fireControlType?.code==FCSCode.Q &&
            b.fireControlType.role==FireControlSystemRole.Primary && b.fireControlType.era==FireControlSystemEra.Predreadnought);
        var torpedo=classes.First(c=>c.torpedoSector?.damageClass==TorpedoDamageClass.G && c.torpedoSector.mountLocationRecords.Count>0);
        async Task CheckWeaponHelp(DossierReference subject,string buttonName,string code,int count)
        {
            game.OpenDossier(subject);
            var button=root.Q<Button>(buttonName);
            Check(button?.text=="?" && !button.tooltip.StartsWith("Ui."),buttonName+" has a localized tooltip");
            Click(button);
            var body=root.Q<VisualElement>("modalBody");
            if(subject.Kind==DossierKind.Battery)
            {
                var tabs=body.Q<TabView>();
                Check(tabs.activeTab.Query(className:"markdown-heading-3").ToList().Count==6,"Fire control help illustrates all six components");
                tabs.selectedTabIndex=1;
            }
            await Task.Delay(150);
            var table=body.Q<MultiColumnListView>();
            var current=table.GetRootElementForIndex(table.selectedIndex);
            Check(table.itemsSource.Count==count && table.selectedItem is string[] values && values[0]==code &&
                current!=null && current.worldBound.Overlaps(table.Q<ScrollView>().contentViewport.worldBound) &&
                current.Query<Label>().ToList().Any(l=>l.text.Contains("<link=")),buttonName+" highlights the matching example with sources");
            Invoke("CloseDialog");
            Check(root.Q<Button>(buttonName)==button,buttonName+" returns to the same weapon dossier");
            Invoke("CloseDialog");
        }
        await CheckWeaponHelp(new(DossierKind.Battery,battery.objectId,""),"FireControlCodeHelpButton","1Q1",65);
        await CheckWeaponHelp(new(DossierKind.Torpedo,torpedo.objectId,""),"TorpedoDamageClassHelpButton","G",9);
        var markdown=new MarkdownRenderer{value="# Heading\n\n| Name | Value |\n| --- | --- |\n| **Armor** | 12 |\n\n- First\n- Second\n\n[Source](https://example.com)",selectable=true};root.Add(markdown);
        Check(markdown.Query<VisualElement>(className:"markdown-table-row").ToList().Count==2,"Markdig renders a real header and data row");
        Check(markdown.Query<Label>().ToList().Any(l=>l.text.Contains("<link=")),"Markdown links retain inline link tags");markdown.RemoveFromHierarchy();
        var labels=(Dictionary<ShipLog,Label>)typeof(NavalGame).GetField("mapLabels",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(game);float maxError=0;
        for(int i=0;i<8;i++)
        {
            game.World.Pan(new Vector2(5,2));await Task.Delay(35);var screen=game.World.ViewCamera.WorldToScreenPoint(game.World.Project(own.position.LatDeg,own.position.LonDeg));var panel=RuntimePanelUtils.ScreenToPanel(root.panel,new Vector2(screen.x,Screen.height-screen.y));var local=root.Q<VisualElement>("viewport").WorldToLocal(panel)+new Vector2(10,8);var actual=labels[own].resolvedStyle.translate;
            maxError=Math.Max(maxError,Vector2.Distance(local,new Vector2(actual.x,actual.y)));
        }
        Check(maxError<1,"Map labels track camera movement within one pixel between status refreshes");
        game.World.Fit();
        var entry=new ShipLogStringLog{time=game.Session.GameState.scenarioState.dateTime,description="Ship lost"};
        own.logs.Add(entry);
        own.mapState=MapState.Destroyed;
        try
        {
            var wrecks=root.Q<Button>("sunkenShips");
            Check(wrecks.Q<Image>().vectorImage==Resources.Load<VectorImage>("Naval/HudIcons/report") &&
                root.Q<Button>("report").Q<Image>().vectorImage!=null &&
                root.Q<Button>("report").Q<Image>().vectorImage==Resources.Load<VectorImage>("Naval/HudIcons/battle-balance"),
                "Sunken ships and the action report have separate icons");
            await Task.Delay(100);
            Check(!wrecks.ClassListContains("command-selected") && labels[own].ClassListContains("hidden"),
                "Sunken ships are hidden by default");
            game.World.SetMode("3D");game.World.CenterOn(own);game.World.Zoom(25);
            Click(wrecks);await Task.Delay(100);
            Check(wrecks.ClassListContains("command-selected") && labels[own].text.Contains(NavalText.Instance.Text("Ui.Sunk")),
                "The wreck overlay identifies the ship as sunk");
            var viewport=root.Q("viewport");
            var pin=viewport.Q<Image>(className:"wreck-pin");
            Check(pin?.vectorImage==wrecks.Q<Image>().vectorImage && pin.worldBound.width>20,"A 3D wreck pin marks the loss position");
            var selection=game.Session.SelectedObjectId;
            var mouse=new Event{type=EventType.MouseDown,button=0,mousePosition=pin.worldBound.center,clickCount=1};
            using(var down=PointerDownEvent.GetPooled(mouse)){down.target=viewport;viewport.SendEvent(down);}
            mouse.type=EventType.MouseUp;
            using(var up=PointerUpEvent.GetPooled(mouse)){up.target=viewport;viewport.SendEvent(up);}
            Check(root.Q<Label>("modalTitle").text==NavalDisplayNames.Ship(own) && root.Q<NavalHistoryChart>()!=null &&
                root.Q<MultiColumnListView>(className:"dossier-log").itemsSource.Cast<string[]>().Any(r=>r[1].Contains(entry.description)) &&
                game.Session.SelectedObjectId==selection,"Clicking a wreck opens its state and log without changing selection");
            Invoke("CloseDialog");
            game.World.SetMode("Chart");await Task.Delay(100);
            var screenPoint=game.World.ViewCamera.WorldToScreenPoint(game.World.Project(own.position.LatDeg,own.position.LonDeg));
            var wreckPoint=RuntimePanelUtils.ScreenToPanel(root.panel,new Vector2(screenPoint.x,Screen.height-screenPoint.y));
            Invoke("MapSelect",wreckPoint,true);
            Check(pin.ClassListContains("hidden") && !root.Q("modal").ClassListContains("hidden") &&
                root.Q<Label>("modalTitle").text==NavalDisplayNames.Ship(own),"The chart marker also accepts a tap");
            Invoke("CloseDialog");
            Click(wrecks);await Task.Delay(100);
            Invoke("MapSelect",wreckPoint,false);
            Check(!wrecks.ClassListContains("command-selected") && labels[own].ClassListContains("hidden") &&
                root.Q("modal").ClassListContains("hidden"),"Turning off the wreck overlay also disables inspection");
            game.World.SetMode("3D");game.World.Fit();
            Click(root.Q<Button>("fleetOob"));
            var fleet=root.Q<TreeView>("units");
            Check(fleet.selectedItem==own && root.Q<Button>("fleetShipState").enabledSelf,"A sunk ship can be inspected from the order of battle");
            Click(root.Q<Button>("fleetShipState"));
            Check(root.Q<Label>("modalTitle").text==NavalDisplayNames.Ship(own) && root.Q<NavalHistoryChart>()!=null &&
                root.Q<MultiColumnListView>(className:"dossier-log").itemsSource.Cast<string[]>().Any(r=>r[1].Contains(entry.description)),
                "The sunk ship retains its history and ship log");
            Invoke("CloseDialog");
            Check(root.Q<TreeView>("units")==fleet && fleet.selectedItem==own,"Closing ship state preserves the fleet selection");
            Invoke("CloseDialog");
            Click(root.Q<Button>("report"));
            var report=root.Q("victoryReport").Q<TabView>();
            report.selectedTabIndex=1;await Task.Delay(150);
            var link=report.Q<Button>("reportShipState-"+own.objectId);
            Check(link!=null && link.text.Contains(NavalText.Instance.Text("Ui.Sunk")),"The report links the sunk ship by ID");
            var reportList=link.GetFirstAncestorOfType<ScrollView>();
            reportList.ScrollTo(link);await Task.Delay(100);
            var plan=link.parent.Q<Image>(className:"victory-plan").image;
            var metrics=link.parent.Query(className:"victory-metric").ToList();
            var damageBar=link.parent.parent.Q(className:"victory-damage");
            Check(damageBar.tooltip.Contains("→") && damageBar.tooltip.Contains("%") &&
                !link.parent.Query<Label>().ToList().Any(l=>l.text.Contains("→")),
                "The damage bar explains the change in damage on hover");
            Check(report.Query(className:"victory-swatch").ToList().Count==3 && plan!=null,
                "Three legend swatches and the ship's plan are visible");
            var icons=new[]{"shots","hits","received","dp-lost","dp-inflicted"};
            Check(metrics.Count==(game.Session.HasPlayerFog?0:5) && metrics.Select((metric,i)=>
                metric.Q<Image>().vectorImage!=null && metric.Q<Image>().vectorImage==Resources.Load<VectorImage>("Naval/HudIcons/stat-"+icons[i]) &&
                !string.IsNullOrEmpty(metric.tooltip) && !string.IsNullOrEmpty(metric.Q<Label>().text)).All(ok=>ok),
                "Each allowed statistic has an icon, description and value in display order");
            Click(link);
            Check(root.Q<Label>("modalTitle").text==NavalDisplayNames.Ship(own) && root.Q<NavalHistoryChart>()!=null,
                "The detail link opens the corresponding ship state");
            Invoke("CloseDialog");
            Check(root.Q("victoryReport").Q<TabView>()==report && report.selectedTabIndex==1 && plan!=null,
                "Closing ship state restores the detail tab and plan");
            Invoke("CloseDialog");await Task.Delay(80);
            Check(plan==null,"Closing the report releases its ship plans");
        }
        finally
        {
            own.mapState=MapState.Deployed;
            own.logs.Remove(entry);
        }
        var result="PASS\n"+string.Join("\n",results)+"\nMaximum label error: "+maxError;System.IO.File.WriteAllText(".artifacts/naval-native-ui-validation.txt",result);return result;
    }
    static void CheckManeuverOrders(NavalGame game, VisualElement root, Action<bool,string> check)
    {
        var session=game.Session;
        var ships=session.GameState.shipLogsOnMap.Where(session.IsPlayerShip).OrderBy(s=>s.GetMaxSpeedKnots()).ToList();
        var fast=ships.Last();
        var slow=ships.First();
        var originalOrders=new[]{fast,slow}.Select(s=>(s.objectId,s.desiredSpeedKnots,s.desiredHeadingDeg)).ToArray();
        var speed=root.Q<FloatField>("speed");
        var heading=root.Q<FloatField>("heading");
        var slider=root.Q<Slider>("speedSlider");
        var viewport=root.Q<VisualElement>("viewport");
        var position=game.World.Project(slow.position.LatDeg,slow.position.LonDeg)+Vector3.up*3;
        var screen=game.World.ViewCamera.WorldToScreenPoint(position);
        var point=RuntimePanelUtils.ScreenToPanel(root.panel,new Vector2(screen.x,Screen.height-screen.y));
        void SelectSlow()
        {
            // Select during pointer dispatch so any slider clamp or blur is queued.
            var mouse=new Event{type=EventType.MouseDown,button=0,mousePosition=point,clickCount=1};
            using var down=PointerDownEvent.GetPooled(mouse);down.target=viewport;viewport.SendEvent(down);
            mouse.type=EventType.MouseUp;
            using var up=PointerUpEvent.GetPooled(mouse);up.target=viewport;viewport.SendEvent(up);
        }
        void Edit(FloatField field,string text,bool submit=false)
        {
            var input=field.Query<TextElement>().ToList().Last();
            input.Focus();field.SelectAll();
            foreach(char c in text)
            {
                using var key=KeyDownEvent.GetPooled(c,KeyCode.None,EventModifiers.None);
                key.target=input;input.SendEvent(key);
            }
            if(!submit)return;
            using var enter=KeyDownEvent.GetPooled('\n',KeyCode.Return,EventModifiers.None);
            enter.target=input;input.SendEvent(enter);
        }
        session.SetDesiredSpeed(slow.objectId,7);
        foreach(var limit in new[]{fast.GetMaxSpeedKnots(),fast.GetMinSpeedKnots()})
        {
            session.SetDesiredSpeed(fast.objectId,limit);
            game.Select(slow);game.Select(fast);
            SelectSlow();
            check(session.SelectedObjectId==slow.objectId && fast.desiredSpeedKnots==limit &&
                slow.desiredSpeedKnots==7 && speed.value==7 && slider.value==7,
                $"Switching from {limit:0.##} kn to a narrower speed range preserves both orders");
        }
        session.SetDesiredSpeed(fast.objectId,7);
        game.Select(fast);Edit(speed,"12");SelectSlow();
        check(fast.desiredSpeedKnots==12 && slow.desiredSpeedKnots==7 && speed.value==7,
            "A pending speed edit belongs to the original ship even when the orders matched");
        game.Select(fast);speed.Focus();SelectSlow();
        speed.value=11;
        check(fast.desiredSpeedKnots==12 && slow.desiredSpeedKnots==11,
            "Leaving an unchanged field releases the old ship before the next input");
        session.SetDesiredHeading(fast.objectId,42);
        session.SetDesiredHeading(slow.objectId,169);
        game.Select(fast);Edit(heading,"222");SelectSlow();
        check(fast.desiredHeadingDeg==222 && slow.desiredHeadingDeg==169 && heading.value==169,
            "A pending course edit is committed before displaying the next ship's course");
        Edit(speed,"999",submit:true);
        check(slow.desiredSpeedKnots==slow.GetMaxSpeedKnots() && speed.value==(float)slow.desiredSpeedKnots,
            "Submitting a speed above the limit displays the accepted order");
        game.Select(null);
        speed.value=5;
        check(slow.desiredSpeedKnots==slow.GetMaxSpeedKnots(),"An inactive field cannot issue another order");
        foreach(var (id,knots,degrees) in originalOrders)
        {
            session.SetDesiredSpeed(id,knots);
            session.SetDesiredHeading(id,degrees);
        }
    }
    public static async Task<string> Run()
    {
        if(!UnityEditor.EditorApplication.isPlaying)throw new InvalidOperationException("Enter Play mode in the naval scene first.");
        var game=UnityEngine.Object.FindAnyObjectByType<NavalGame>();
        for(int i=0;i<200&&!game.Ready;i++)await Task.Delay(50);
        if(!game.Ready)throw new Exception("Archive did not initialize.");
        var results=new List<string>();
        var root=game.GetComponent<UIDocument>().rootVisualElement;
        void Check(bool value,string message){if(!value)throw new Exception(message);results.Add(message);}
        void Close()=>typeof(NavalGame).GetMethod("CloseDialog",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(game,null);
        void Click(Button button){if(button==null)throw new Exception("Missing button");button.Focus();using var e=NavigationSubmitEvent.GetPooled();button.SendEvent(e);}
        void Clear()=>typeof(NavalGame).GetMethod("ClearDialogs",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(game,new object[]{false});
        void CheckPage(string pageName)
        {
            var page=root.Q<VisualElement>(pageName);
            Check(game.CurrentScreen==pageName && page.resolvedStyle.display==DisplayStyle.Flex
                && Mathf.Abs(page.worldBound.yMax-root.Q<VisualElement>("root").worldBound.yMax)<2,
                pageName+" fills the screen down to its bottom edge");
            Check(root.Q<VisualElement>("shipTactical")==null && root.Q<DropdownField>("target")==null,
                pageName+" contains no obsolete tactical target controls");
        }
        game.ReturnToArchive();
        await Task.Delay(100);
        CheckPage("archive");
        await game.OpenScenarioAsync("RJH - Battle of Ulsan.scen.xml");
        await Task.Delay(100);
        CheckPage("briefing");
        game.StartParticipation(BattleParticipationMode.FleetCommand);
        var own=game.Session.GameState.shipLogsOnMap.First(s=>game.Session.IsPlayerShip(s));
        var friend=game.Session.GameState.shipLogsOnMap.First(s=>s!=own&&game.Session.IsPlayerShip(s));
        var enemy=game.Session.GameState.shipLogsOnMap.First(s=>!game.Session.IsPlayerSideMember(s));
        game.Select(own);await Task.Delay(100);
        // No yield between selections: a periodic update must not mask a stale inspector.
        var status=root.Q<VisualElement>("damageTable");
        var previousRow=status[0];
        var log=root.Q<ScrollView>("battleLog").contentContainer;
        var logRow=log.Children().FirstOrDefault();
        game.Select(friend);
        Check(root.Q<Foldout>("shipSection").text==friend.GetMemberName() &&
            root.Q<Label>("currentManeuver").text==game.CurrentManeuverSummary && status[0]!=previousRow,
            "Switching units refreshes the inspector before the next frame");
        var currentRow=status[0];
        game.Select(friend);
        Check(status[0]==currentRow && log.Children().FirstOrDefault()==logRow,
            "Reselecting a unit preserves its rows and selection does not rebuild the log");
        CheckManeuverOrders(game,root,Check);
        game.Select(own);
        foreach(bool right in new[]{false,true})
        foreach(bool bottom in new[]{false,true})
        {
            var point=new Vector2(right?root.layout.width-12:12,bottom?root.layout.height-12:12);
            game.ShowTacticalMenu(own,point);await Task.Delay(100);
            var menu=root.Q<VisualElement>("tacticalContextMenu");
            var anchor=root.LocalToWorld(point);
            var main=menu.worldBound;
            Check((right?main.xMax<anchor.x:main.xMin>anchor.x) && (bottom?main.yMax<anchor.y:main.yMin>anchor.y),
                $"Menu opens away from the edges at {point}");
            var show=menu.Q<VisualElement>("contextShowMenu");
            var misc=menu.Q<VisualElement>("contextMiscMenu");
            var orderOfBattle=menu.Q<Button>("contextOrderOfBattle");
            Check(orderOfBattle?.parent==menu && orderOfBattle.text==NavalCombatStrings.Text("Ui.Order of Battle"),
                "Order of Battle & Doctrine is on the main ship menu");
            Check(!show.visible && !misc.visible,"Both submenus start closed");
            Click(menu.Q<Button>("contextShow"));await Task.Delay(60);
            Check(show.visible && !misc.visible && show.Query<Button>().ToList().Select(b=>b.text).SequenceEqual(
                new[]{"Ship Class","Named Ship","Ship State","Leader"}.Select(k=>NavalCombatStrings.Text("Ui."+k))),
                "Show contains the four inspection entries in order");
            Click(menu.Q<Button>("contextMisc"));await Task.Delay(60);
            Check(!show.visible && misc.visible && misc.Query<Button>().ToList().Single().text==NavalCombatStrings.Text("Ui.TorpedoAnalysis.Title"),
                "Misc replaces Show and contains the analysis entry");
            foreach(var box in new[]{main,show.worldBound,misc.worldBound})
                Check(root.worldBound.Contains(box.min)&&root.worldBound.Contains(box.max),"Menu fits inside the panel");
            foreach(var panel in new[]{show,misc})
                Check(right?panel.worldBound.xMax<=main.xMin+1:panel.worldBound.xMin>=main.xMax-1,
                    "Submenu opens on the free side of the parent menu");
        }
        game.ShowTacticalMenu(friend,new Vector2(400,200));
        Check(root.Q<VisualElement>("tacticalContextMenu").Query<Button>().ToList().Any(b=>b.text==NavalCombatStrings.Text("Ui.Shell.Relative")),"Friendly-ship menu includes relative station keeping");
        Check(root.Q<Button>("contextManualTarget")==null,"Manual Target is absent for friendly ships");
        var gun=own.batteryStatus[0].mountStatus[0];
        var originalTarget=gun.firingTargetObjectId;
        var originalAmmo=gun.ammunitionType;
        var fireMode=own.doctrine.fireAutomaticType;
        var ammoMode=own.doctrine.ammunitionSwitchAutomaticType;
        var previous=(fireMode.isInherited,fireMode.value,ammoMode.isInherited,ammoMode.value);
        try
        {
            fireMode.isInherited=ammoMode.isInherited=false;
            foreach(var fire in new[]{AutomaticType.Manual,AutomaticType.Automatic})
            foreach(var ammo in new[]{AutomaticType.Manual,AutomaticType.Automatic})
            {
                fireMode.value=fire;
                ammoMode.value=ammo;
                game.ShowTacticalMenu(enemy,new Vector2(400,200));
                Click(root.Q<Button>("contextManualTarget"));
                Check((root.Q("ManualTargetFireWarning")!=null)==(fire==AutomaticType.Automatic) &&
                    (root.Q("ManualTargetAmmoWarning")!=null)==(ammo==AutomaticType.Automatic),
                    $"Manual Target warnings reflect fire {fire} and ammunition {ammo}");
                Click(root.Q<Button>("manualTargetAll"));
                var row=root.Q("gun-0-0");
                Check(row.Q<DropdownField>(className:"target-choice").index==1 && root.Q("director-0-0")!=null &&
                    root.Q("rapid-0-Port")!=null && root.Q("torpedo-0")!=null,"Manual Target lists guns, directors, rapid fire and tubes");
                row.Q<DropdownField>(className:"target-ammo").index=1;
                Close();
                Check(gun.firingTargetObjectId==originalTarget && gun.ammunitionType==originalAmmo,"Closing discards staged target and ammunition changes");
            }
        }
        finally
        {
            (fireMode.isInherited,fireMode.value,ammoMode.isInherited,ammoMode.value)=previous;
        }
        game.ShowTacticalMenu(enemy,new Vector2(400,200));
        Click(root.Q<VisualElement>("tacticalContextMenu").Q<Button>());
        Check(own.shipLevelFiringTargetObjectId==enemy.objectId,"Enemy-menu attack targets the clicked ship");
        game.Session.DetachShip(friend.objectId);
        async Task CheckApplyFocus(string kind,ShipLog reference=null)
        {
            game.OpenFormation(own,kind,reference);
            await Task.Delay(60);
            var apply=root.Q("modalActions").Query<Button>().ToList().Last();
            Check(root.focusController.focusedElement==apply && apply.text==NavalCombatStrings.Text("Ui.Shell.Apply"),kind+" starts on Apply");
        }
        var (yards,azimuth)=MeasureUtils.MeasurePoint(friend.position,own.position);
        var originalMode=own.controlMode;
        await CheckApplyFocus("FollowParameters",friend);
        Click(root.Q<Button>("orderUseCurrent"));
        Check(root.Q<DoubleField>("orderDistance").value==yards && root.Q<DoubleField>("orderBearing")==null,
            "Advanced follow fills only the current spacing");
        Close();
        await CheckApplyFocus("RelativeParameters",friend);
        foreach(var absolute in new[]{false,true})
        {
            root.Q<Toggle>("orderAbsolute").value=absolute;
            Click(root.Q<Button>("orderUseCurrent"));
            var expected=absolute?azimuth:MeasureUtils.NormalizeAngle(azimuth-friend.headingDeg);
            Check(root.Q<DoubleField>("orderDistance").value==yards && root.Q<DoubleField>("orderBearing").value==expected,
                absolute?"Advanced relative fills true bearing":"Advanced relative measures from the reference ship's bow");
        }
        Close();
        Check(own.controlMode==originalMode,"Filling the current position does not issue an order");
        game.Session.SetFollowTarget(own.objectId,friend.objectId);
        game.OpenFormation(own,"FollowParameters");
        var distance=root.Q<DoubleField>("orderDistance");distance.value=-1;
        var before=own.followDistanceYards;
        Click(root.Q<VisualElement>("modalActions").Query<Button>().ToList().Last());
        Check(own.followDistanceYards==before&&!string.IsNullOrEmpty(root.Q<Label>("orderValidation").text),"Invalid spacing keeps the dialog open and model unchanged");
        distance.value=725;Click(root.Q<VisualElement>("modalActions").Query<Button>().ToList().Last());
        Check(own.followDistanceYards==725,"Applying follow parameters reaches BattleSession");
        game.Session.SetRelativeTarget(own.objectId,friend.objectId);game.OpenFormation(own,"RelativeParameters");
        root.Q<DoubleField>("orderDistance").value=900;root.Q<DoubleField>("orderBearing").value=45;root.Q<Toggle>("orderAbsolute").value=true;
        Click(root.Q<VisualElement>("modalActions").Query<Button>().ToList().Last());
        Check(own.relativeToTargetDistanceYards==900&&own.relativeToTargetAzimuth==45&&own.relativeToAbsolute,"Relative parameters preserve distance, bearing and absolute mode");
        foreach(var kind in new[]{"FollowFormation","RelativeFormation"})
        {
            await CheckApplyFocus(kind);
            Check(root.Q<DoubleField>("orderDistance")!=null && root.Q<Button>("orderUseCurrent")==null,kind+" opens its own parameter form");
            Close();
        }
        game.Session.SetSimulationSpeed(SimulationSpeed.Fast);
        game.OpenDossier(new(DossierKind.ShipState,own.objectId,""));
        Check(game.Session.Speed==SimulationSpeed.Paused,"Opening a dossier pauses simulation");
        Check(root.Q<VisualElement>("modalActions").Query<Button>().ToList().Count==1,"Dossier footer contains only close, no battle-management buttons");
        var refs=new List<DossierReference>{new(DossierKind.ShipClass,own.shipClass.objectId,""),new(DossierKind.NamedShip,own.namedShip.objectId,""),new(DossierKind.Torpedo,own.shipClass.objectId,"")};
        if(own.leader!=null)refs.Add(new(DossierKind.Leader,own.leader.objectId,""));
        if(own.shipClass.batteryRecords.Count>0)refs.Add(new(DossierKind.Battery,own.shipClass.batteryRecords[0].objectId,""));
        foreach(var reference in refs){game.OpenDossier(reference);await Task.Delay(30);Check(!root.Q<VisualElement>("modal").ClassListContains("hidden"),reference.Kind+" dossier renders");Close();}
        Check(game.Session.Speed==SimulationSpeed.Paused,"Closing a child dossier preserves its parent and paused state");Close();Check(game.Session.Speed==SimulationSpeed.Fast,"Closing the last dossier restores previous speed");game.Session.SetSimulationSpeed(SimulationSpeed.Paused);
        game.OpenTorpedoAnalysis(own);await Task.Delay(100);Check(root.Query<NavalTorpedoDiagram>().ToList().Count==1,"Torpedo analysis contains the interactive diagram");Close();
        game.Session.StartObserverBattle();game.Select(own);game.ShowTacticalMenu(own,new Vector2(400,200));
        Check(!root.Q<VisualElement>("tacticalContextMenu").Query<Button>().ToList().Any(b=>b.text==NavalCombatStrings.Text("Ui.Shell.Detach")),"Observer context menu offers inspections without commands");
        Check(!game.TryIssueMapCourse(35,130),"Observer sea click remains read-only");
        root.Q<DropdownField>("language").value="English";await Task.Delay(30);root.Q<DropdownField>("language").value="简体中文";await Task.Delay(30);
        Check(game.LastError==null,"Language refresh and all UI checks produce no application error");
        Clear();game.ReturnToArchive();
        var report="PASS\n"+string.Join("\n",results);System.IO.Directory.CreateDirectory(".artifacts");System.IO.File.WriteAllText(".artifacts/naval-ui-validation.txt",report);return report;
    }
}
}
