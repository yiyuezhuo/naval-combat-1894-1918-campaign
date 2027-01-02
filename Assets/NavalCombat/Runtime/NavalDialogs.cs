using CoreUtils;
using NavalCombat.Application;
using NavalCombat.Avalonia.Resources;
using NavalCombat.Avalonia.ViewModels;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    sealed class DialogPage
    {
        public string Title;
        public string Size;
        public VisualElement Body;
        public VisualElement Actions=new();
        public Action Dispose;
    }
    readonly Stack<DialogPage> pages=new();
    VisualElement dialogLayer,dialogFrame,dialogBody,dialogActions;
    Label dialogTitle;

    void SetupDialogFrame()
    {
        dialogLayer=Q<VisualElement>("modal");
        dialogFrame=dialogLayer.Q<VisualElement>(className:"dialog");
        dialogTitle=dialogFrame.Q<Label>("modalTitle");
        dialogBody=dialogFrame.Q<VisualElement>("modalBody");
        dialogActions=dialogFrame.Q<VisualElement>("modalActions");
    }

    VisualElement contextMenu;
    static string U(string key,params object[] args)=>NavalCombatStrings.Text(key,args);
    static Label Text(string value,string css="prose") {var label=new Label(value);label.AddToClassList(css);return label;}
    Button ActionButton(VisualElement parent,string label,Action action,bool enabled=true)
    {
        var button=new Button(()=>Execute(action)){text=label};button.SetEnabled(enabled);parent.Add(button);return button;
    }
    DialogPage PushDialog(string title,VisualElement body,Action dispose=null,string size="compact")
    {
        CloseContext();
        if(!modal){modalSpeed=Session?.Speed??SimulationSpeed.Paused;Session?.SetSimulationSpeed(SimulationSpeed.Paused);}
        CancelMapGestures();
        modal=true;
        audioPlayer.SetPresentationState(CurrentScreen=="battle",true,World);
        var page=new DialogPage{Title=title,Body=body,Dispose=dispose,Size=size};page.Actions.AddToClassList("toolbar");pages.Push(page);
        ActionButton(page.Actions,L("Close"),CloseDialog);RenderDialog();return page;
    }
    void RenderDialog()
    {
        if(pages.Count==0)return;
        var page=pages.Peek();
        foreach(var size in new[]{"compact","medium","large"})dialogFrame.EnableInClassList("dialog-"+size,page.Size==size);
        dialogTitle.text=page.Title;
        dialogBody.Clear();dialogBody.Add(page.Body);
        dialogActions.Clear();dialogActions.Add(page.Actions);
        dialogLayer.RemoveFromClassList("hidden");
        page.Actions.Q<Button>()?.Focus();
    }
    void HideDialogFrame()
    {
        modal=false;
        dialogLayer.AddToClassList("hidden");
        // Pages still on the stack are restored by RenderDialog. Release the last page's tree.
        dialogBody.Clear();
        dialogActions.Clear();
        dialogTitle.text="";
    }
    void CloseDialog()
    {
        if(pages.Count>0)pages.Pop().Dispose?.Invoke();
        if(pages.Count>0){RenderDialog();return;}
        HideDialogFrame();
        audioPlayer.SetPresentationState(CurrentScreen=="battle",false,World);
        // An external seat may have started resolution while this planning dialog was open.
        if(Session?.Phase==BattlePhase.Running && !(Session.ResolvingTurn && Session.Speed!=SimulationSpeed.Paused))
            Session.SetSimulationSpeed(modalSpeed);
    }
    void ClearDialogs(bool resume=false)
    {
        while(pages.Count>0)pages.Pop().Dispose?.Invoke();
        HideDialogFrame();
        CloseContext();
        audioPlayer.SetPresentationState(CurrentScreen=="battle",false,World);
        if(resume && Session?.Phase==BattlePhase.Running)Session.SetSimulationSpeed(modalSpeed);
    }
    void Confirm(string title,Action action)
    {
        var page=PushDialog(title,Text(U("Ui.Pause.DiscardConfirm")));
        page.Actions.Clear();ActionButton(page.Actions,U("Ui.Pause.Cancel"),CloseDialog);
        ActionButton(page.Actions,U("Ui.Pause.Confirm"),()=>{ClearDialogs();action();});
    }
    void OpenEndDecision()
    {
        var title = Message("Conclude battle?", "戦闘を終了しますか？", "结束海战？", "結束海戰？");
        var body = Session.PendingEndCause == BattleEndCause.Disengagement
            ? Message(
                "The opposing fleets have disengaged. You can end the battle or continue the pursuit.",
                "両艦隊は接触を失いました。海戦を終了するか、追撃を続けることができます。",
                "敌我舰队已脱离接触。可以结束海战，也可以继续追击。",
                "敵我艦隊已脫離接觸。可以結束海戰，也可以繼續追擊。")
            : Message(
                "Fewer than two fleets remain operational. You can continue fighting with any weapons still available.",
                "行動可能な艦隊が二つ未満になりました。使用可能な兵装で戦闘を続行できます。",
                "仍能作战的舰队已不足两方。可以结束海战，也可以用剩余武器继续交战。",
                "仍能作戰的艦隊已不足兩方。可以結束海戰，也可以用剩餘武器繼續交戰。");
        var page = PushDialog(title, Text(body));
        void Decide(bool end) { ClearDialogs(); Session.ResolveEndDecision(end); }
        page.Actions.Clear();
        ActionButton(page.Actions, Message("Continue fighting","戦闘続行","继续交战","繼續交戰"), () => Decide(false));
        ActionButton(page.Actions, Message("Conclude battle","戦闘終了","结束海战","結束海戰"), () => Decide(true));
    }

    void OpenPause()
    {
        var body=new VisualElement{name="pauseMenu"};body.AddToClassList("menu-body");body.Add(Text(Session?.ScenarioTitle??L("ScenarioArchiveNavalCombat")));
        PushDialog(U("Ui.Pause.Paused"),body).Actions.Clear();
        ActionButton(body,U("Ui.Pause.Resume"),CloseDialog);
        AgentPauseButton(body);
        ActionButton(body,U("Ui.Pause.Settings"),OpenSettingsDialog);
        if(Session!=null)
        {
            if(host != null && Session.Phase!=BattlePhase.Ended)ActionButton(body,host.SuspendLabel,()=>host.Suspend(Session));
            if(host == null)ActionButton(body,U("Ui.Pause.Restart"),()=>Confirm(U("Ui.Pause.Restart"),LoadChosen));
            ActionButton(body,L("ActionReport"),OpenReport);
            AddReplayActions(body, false);
            if(host!=null && Session.Phase==BattlePhase.Ended)
                AddReturnToCampaign(body);
            else
                ActionButton(body,Message("Conclude battle","戦闘終了","结束战斗","結束戰鬥"),()=>Confirm(L("AfterActionReport"),()=>{Session.ConcludeBattle("Action concluded by player.");OpenReport();}),Session.Phase==BattlePhase.Running);
        }
        if(host == null)AddScenarioReturn(body,confirm:true);
        ActionButton(body,MenuNavigation.ReturnLabel,()=>Confirm(MenuNavigation.ReturnLabel,MenuNavigation.Return));
    }
    void AddScenarioReturn(VisualElement parent,bool confirm=false)
    {
        var isTutorial=(Session?.CurrentScenarioId ?? chosen?.Id) is TutorialScenario or MediumTutorialScenario;
        var label=isTutorial ? Message("Return to tutorial","チュートリアルに戻る","返回教程","返回教學") : U("Ui.Pause.Scenarios");
        Action leave=isTutorial ? MenuNavigation.ReturnToTutorial : ReturnToArchive;
        var button=ActionButton(parent,label,()=>
        {
            if(confirm)Confirm(label,leave);
            else {ClearDialogs();leave();}
        });
        if(isTutorial)button.name="returnToTutorial";
    }
    void AddReturnToCampaign(VisualElement parent)
    {
        ActionButton(parent,Message("Return to campaign","戦略画面に戻る","返回战略界面","返回戰略介面"),host.ReturnToHost).name="returnToCampaign";
    }
    void OpenReport() => OpenReportPage(true);
    void OpenReportPage(bool finish)
    {
        if(Session==null)return;
        if(Session.Phase==BattlePhase.Ended)
        {
            lastPhase=Session.Phase;
            // A selected enemy contact now has a full inspector, even without reselection.
            RefreshContactPresentation();
            nextRefresh=nextPanelRefresh=0;
            if(finish)host?.Finish(Session);
        }
        var plans=new VictoryPlans();
        var page=PushDialog(L("AfterActionReport"),BuildVictoryReport(plans),plans.Dispose,"large");
        if(Session.Phase==BattlePhase.Ended)
        {
            page.Actions.Clear();ActionButton(page.Actions,L("ViewFinalSituation"),()=>ClearDialogs());
            AddReplayActions(page.Actions, true);
            if(host!=null)
            {
                AddReturnToCampaign(page.Actions);
                return;
            }
            ActionButton(page.Actions,U("Ui.Pause.Restart"),()=>Confirm(U("Ui.Pause.Restart"),LoadChosen));
            AddScenarioReturn(page.Actions);
        }
    }
    void OpenFault(string message,string details)
    {
        LastError=details;
        Debug.LogError(message + "\n" + details);
        var body=new VisualElement();body.AddToClassList("grow");body.Add(Text(message));
        var technical=new TextField(L("TechnicalDetailsSelectable")){value=details??message,multiline=true,isReadOnly=true};technical.AddToClassList("fault-details");body.Add(technical);
        var page=PushDialog(L("TheRequestedTacticalOrderIsNotValid"),body);
        ActionButton(page.Actions,L("CopyErrorDetails"),()=>GUIUtility.systemCopyBuffer=technical.value);
        if(host != null)
        {
            ActionButton(page.Actions,host.SuspendLabel,()=>host.Suspend(Session));
            return;
        }
        ActionButton(page.Actions,U("Ui.Pause.Restart"),()=>{ClearDialogs();LoadChosen();});
        AddScenarioReturn(page.Actions);
    }
    void OpenCommandError(string message)=>PushDialog(L("TheRequestedTacticalOrderIsNotValid"),Text(message));
    void Tactical(Action action)
    {
        try{action();RefreshSelection(true);RefreshDivisionOrders(SelectedShip);}
        catch(InvalidOperationException e){OpenCommandError(e.Message);}
        catch(ArgumentException e){OpenCommandError(e.Message);}
    }
    void CloseContext(){contextMenu?.RemoveFromHierarchy();contextMenu=null;}
    // Prefer the far edge of the anchor. Flip if the menu won't fit, then
    // clamp only when neither side offers enough room.
    const float MenuMargin=8;
    static float MenuOffset(float start,float end,float size,float extent)
    {
        float limit=Mathf.Max(MenuMargin,extent-MenuMargin-size);
        bool flip=end>limit && (start-size>=MenuMargin || start>extent-end);
        return Mathf.Clamp(flip?start-size:end,MenuMargin,limit);
    }
    void LayoutContextMenu(VisualElement menu,Vector2 point,List<(Button button,VisualElement panel)> groups)
    {
        void Position(GeometryChangedEvent _)
        {
            if(menu.panel==null || !(menu.layout.width>0 && menu.layout.height>0))return;
            var bounds=root.layout.size;
            float x=MenuOffset(point.x-4,point.x+4,menu.layout.width,bounds.x);
            float y=MenuOffset(point.y-4,point.y+4,menu.layout.height,bounds.y);
            menu.style.translate=new Translate(x,y);
            foreach(var (button,panel) in groups)
            {
                if(!(panel.layout.width>0 && panel.layout.height>0))continue;
                float left=MenuOffset(x,x+menu.layout.width,panel.layout.width,bounds.x);
                float top=Mathf.Clamp(y+button.layout.y-panel.resolvedStyle.paddingTop,MenuMargin,
                    Mathf.Max(MenuMargin,bounds.y-MenuMargin-panel.layout.height));
                panel.style.translate=new Translate(left-x,top-y);
                button.EnableInClassList("context-opens-left",left<x);
            }
        }
        menu.RegisterCallback<GeometryChangedEvent>(Position);
        foreach(var (button,panel) in groups)
        {
            button.RegisterCallback<GeometryChangedEvent>(Position);
            panel.RegisterCallback<GeometryChangedEvent>(Position);
        }
        root.RegisterCallback<GeometryChangedEvent>(Position);
        menu.RegisterCallback<DetachFromPanelEvent>(_=>root.UnregisterCallback<GeometryChangedEvent>(Position));
    }
    void ChangeDivisionMission(ShipLog leader,TorpedoMission mission,LatLon objective=null,
        LatLon rally=null,LatLon waypoint=null,bool? repeat=null,bool clear=false,LatLon exit=null)
    {
        var state=leader.TorpedoPlan;
        var route=state?.missionRoute?.ToList()??new List<LatLon>();
        if(waypoint!=null)route.Add(waypoint);
        Session.SetTorpedoMission(leader.objectId,mission,clear?null:objective??state?.objectivePosition,
            clear?null:rally??state?.rallyPosition,clear?null:route,repeat??state?.repeatAttack??false,
            clear?null:exit??state?.withdrawalPoint,
            clear || exit!=null || state?.withdrawalCourseDeg is not >=0 ? null : state.withdrawalCourseDeg,
            preservePause:clear || repeat.HasValue || objective!=null || waypoint!=null || rally!=null || exit!=null);
        if (mission == TorpedoMission.IndependentAttack && leader == SelectedShip) divisionExpanded = true;
    }

    void IssueDivisionOrder(ShipLog leader,TorpedoManeuverOrder order,ShipLog target=null)
    {
        Session.SetTorpedoManeuverOrder(leader.objectId,order,target?.objectId);
    }

    public void ShowTacticalMenu(ShipLog hit,Vector2 panelPosition)
    {
        CloseContext();if(hit==null || Session==null || !Session.CanDisplay(hit))return;
        if(World.ViewMode=="Bridge" && EntityManager.Instance.Get<ShipLog>(World.BridgeObserverId) is {} observer)Select(observer);
        var actor=selection as ShipLog;
        if(actor==null){Select(hit);actor=hit;}
        var menu=contextMenu=new VisualElement{name="tacticalContextMenu",userData=hit};
        menu.AddToClassList("tactical-context");
        var groups=new List<(Button button,VisualElement panel)>();
        void Expand(VisualElement active)
        {
            foreach(var (button,panel) in groups)
            {
                panel.style.visibility=panel==active?Visibility.Visible:Visibility.Hidden;
                button.EnableInClassList("context-expanded",panel==active);
            }
        }
        // Allow a diagonal path across adjacent rows into an open submenu.
        void OnHover(Button button,VisualElement panel)
        {
            IVisualElementScheduledItem hover=null;
            button.RegisterCallback<PointerEnterEvent>(e=>
            {
                if(e.pointerType==UnityEngine.UIElements.PointerType.mouse)
                    hover=button.schedule.Execute(()=>Expand(panel)).StartingIn(150);
            });
            button.RegisterCallback<PointerLeaveEvent>(_=>hover?.Pause());
        }
        VisualElement Group(string id,string label)
        {
            // Keep hidden panels measurable and inside the existing outside-click boundary.
            var panel=new VisualElement{name=id+"Menu"};
            panel.AddToClassList("tactical-context");
            panel.AddToClassList("context-submenu");
            panel.style.visibility=Visibility.Hidden;
            void Open(){Expand(panel);panel.Q<Button>()?.Focus();}
            var button=ActionButton(menu,label,Open);
            button.name=id;
            button.AddToClassList("context-item");
            button.AddToClassList("context-group");
            var arrow=new VisualElement{pickingMode=PickingMode.Ignore};
            arrow.AddToClassList("context-arrow");button.Add(arrow);
            groups.Add((button,panel));
            OnHover(button,panel);
            button.RegisterCallback<NavigationMoveEvent>(e=>
            {
                if(e.direction==NavigationMoveEvent.Direction.Right){Open();e.StopPropagation();}
            });
            panel.RegisterCallback<NavigationMoveEvent>(e=>
            {
                if(e.direction==NavigationMoveEvent.Direction.Left){Expand(null);button.Focus();e.StopPropagation();}
            });
            return panel;
        }
        Button Item(string label,Action action,bool enabled=true,VisualElement parent=null)
        {
            var button=ActionButton(parent??menu,label,()=>{CloseContext();Tactical(action);},enabled);
            button.AddToClassList("context-item");
            if(parent==null)OnHover(button,null);
            return button;
        }
        bool can=Session.Phase==BattlePhase.Running&&Session.IsPlayerShip(actor)&&actor.mapState==MapState.Deployed&&actor.operationalState==ShipOperationalState.Operational;
        bool division=can && actor.IsManeuverLeader() && Session.CanOrderTorpedoDivision(actor);
        bool contact=Session.IsContact(hit);
        if(contact)
        {
            Item(ContactTitle(),()=>Select(hit));
            if(can && actor!=hit)Item(U("Core.TheaterPosture.Attack"),()=>Session.SetAttackConstraint(actor.objectId,hit.objectId),Session.GameState.CanSee(actor,hit));
            if(can && actor.shipLevelFiringTargetObjectId==hit.objectId)Item(L("CancelAttack"),()=>Session.CancelAttackConstraint(actor.objectId));
        }
        else if(hit==actor)
        {
            if(can&&!actor.IsLandBattery())
            {
                if(division)
                {
                    var missions=Group("contextMission",L("DivisionMission"));
                    var plan=actor.TorpedoPlan;
                    foreach(TorpedoMission option in Enum.GetValues(typeof(TorpedoMission)))
                    {
                        bool active=(plan?.mission??TorpedoMission.Automatic)==option;
                        Item((active?"✓ ":"")+NavalCombatStrings.EnumLabel(option),
                            ()=>ChangeDivisionMission(actor,option),parent:missions).name="mission"+option;
                    }
                    if(plan?.mission==TorpedoMission.IndependentAttack)
                    {
                        Item((plan.repeatAttack?"✓ ":"")+L("RepeatAttack"),
                            ()=>ChangeDivisionMission(actor,plan.mission,repeat:!plan.repeatAttack),parent:missions);
                        Item(L("ClearRaidPoints"),()=>ChangeDivisionMission(actor,plan.mission,clear:true),parent:missions);
                    }
                    var orders=Group("contextDivision",L("DestroyerOrders"));
                    foreach(TorpedoManeuverOrder order in Enum.GetValues(typeof(TorpedoManeuverOrder)))
                    {
                        var selectedOrder=actor.torpedoManeuver?.order==order;
                        var label=(selectedOrder?"✓ ":"")+NavalCombatStrings.EnumLabel(order);
                        Item(label,()=>IssueDivisionOrder(actor,order),parent:orders).name="division"+order;
                    }
                }
                Item(L("Detach"),()=>Session.DetachShip(actor.objectId));
                Item(U("Ui.Reverse Control Chain"),()=>Session.ReverseControlChain(actor.objectId)).name="contextReverse";
                Item(U("Ui.Arrange formation in relative bearing"),()=>OpenFormation(actor,"RelativeFormation")).name="contextRelativeFormation";
                Item(U("Ui.Arrange formation in follow chain"),()=>OpenFormation(actor,"FollowFormation")).name="contextFollowFormation";
            }
        }
        else if(can && Session.GetSideId(actor)==Session.GetSideId(hit)&&!actor.IsLandBattery())
        {
            Item(L("Follow"),()=>Session.SetFollowTarget(actor.objectId,hit.objectId));
            Item(L("Relative"),()=>Session.SetRelativeTarget(actor.objectId,hit.objectId));
            if(division || (actor.IsTorpedoCraft() && Session.CanOrderTorpedoDivision(actor)))
                Item(L("Screen"),()=>Session.SetScreenTarget(actor.objectId,hit.objectId),
                    actor.CanBeScreened() && hit.CanBeScreened() && actor.CheckGiveControlTo(hit)==ShipLog.CheckGiveControlToResult.Ok).name="contextScreen";
            var advanced=Group("contextAdvanced",L("AdvancedOrders"));
            Item(L("AdvancedFollow"),()=>OpenFormation(actor,"FollowParameters",hit),parent:advanced).name="contextAdvancedFollow";
            Item(L("AdvancedRelative"),()=>OpenFormation(actor,"RelativeParameters",hit),parent:advanced).name="contextAdvancedRelative";
            if(actor.controlMode==ControlMode.FollowTarget)Item(L("EditFollowParameter"),()=>OpenFormation(actor,"FollowParameters"),parent:advanced);
            if(actor.controlMode==ControlMode.RelativeToTarget)Item(L("EditRelativeParameter"),()=>OpenFormation(actor,"RelativeParameters"),parent:advanced);
        }
        else if(can && Session.GetSideId(actor)!=Session.GetSideId(hit))
        {
            Item(U("Core.TheaterPosture.Attack"),()=>Session.SetAttackConstraint(actor.objectId,hit.objectId));
            if(!string.IsNullOrWhiteSpace(actor.shipLevelFiringTargetObjectId))Item(L("CancelAttack"),()=>Session.CancelAttackConstraint(actor.objectId));
        }
        if(can && Session.GetSideId(actor)!=Session.GetSideId(hit))
        {
            if(division && !hit.IsLandBattery())
            {
                Item(L("PrepareDivisionAttack"),()=>IssueDivisionOrder(actor,TorpedoManeuverOrder.PrepareAttack,hit))
                    .name="contextPrepareDivisionAttack";
                Item(L("OrderDivisionAttack"),()=>IssueDivisionOrder(actor,TorpedoManeuverOrder.TorpedoAttack,hit))
                    .name="contextOrderDivisionAttack";
            }
            Item(L("ManualTarget")+"…",()=>OpenManualTarget(actor,hit),
                hit.mapState==MapState.Deployed && hit.operationalState==ShipOperationalState.Operational && Session.GameState.CanSee(actor,hit))
                .name="contextManualTarget";
            Item(U("Ui.TorpedoAnalysis.Attack"),()=>OpenTorpedoAnalysis(actor,hit),
                HasTorpedoMounts(actor) && hit.mapState==MapState.Deployed && hit.operationalState==ShipOperationalState.Operational)
                .name="contextTorpedoAttack";
        }
        if(Session.IsObserverMode || (Session.PlayerRootGroupId!=null && !Session.IsPlayerSideMember(hit)))
            Item(L("AttackDetails"),()=>OpenAttackDetails(hit)).name="contextAttackDetails";
        if(Session.CanInspect(hit))
            Item(U("Ui.Order of Battle"),()=>OpenFleetDialog(false,hit)).name="contextOrderOfBattle";
        if(hit==actor&&!contact)
        {
            var show=Group("contextShow",Message("Show","表示","查看","查看"));
            Item(U("Ui.Ship Class"),()=>OpenDossier(new(DossierKind.ShipClass,hit.shipClass.objectId,"")),parent:show);
            Item(U("Ui.Named Ship"),()=>OpenDossier(new(DossierKind.NamedShip,hit.namedShip.objectId,"")),hit.namedShip!=null,show);
            Item(U("Ui.Ship State"),()=>OpenShipState(hit),parent:show);
            var aboard=LeadersAboard(hit);
            var leader=aboard.FirstOrDefault(person=>person.objectId==previewLeaderId)??aboard.FirstOrDefault()??hit.leader;
            Item(U("Ui.Leader"),()=>OpenDossier(new(DossierKind.Leader,leader.objectId,"")),leader!=null,show);

            var misc=Group("contextMisc",U("Ui.Misc"));
            Item(U("Ui.TorpedoAnalysis.Title"),()=>OpenTorpedoAnalysis(hit),HasTorpedoMounts(hit),misc);
        }
        foreach(var group in groups)menu.Add(group.panel);
        root.Add(menu);
        LayoutContextMenu(menu,panelPosition,groups);
        menu.Q<Button>()?.Focus();
    }
    public void OpenFormation(ShipLog ship,string kind,ShipLog reference=null)
    {
        bool formation=kind.EndsWith("Formation"),relative=kind.StartsWith("Relative");
        var body=new ScrollView();body.AddToClassList("grow");
        var distance=new DoubleField(L("DistanceYards")){name="orderDistance",value=formation?(relative?250:500):relative?ship.relativeToTargetDistanceYards:ship.followDistanceYards};
        var bearing=new DoubleField(L("BearingDegrees")){name="orderBearing",value=formation?90:ship.relativeToTargetAzimuth};
        var absolute=new Toggle(L("AbsoluteBearingFromTrueNorth")){name="orderAbsolute",value=!formation&&ship.relativeToAbsolute};
        var error=Text("","validation-error");error.name="orderValidation";
        if(reference!=null)
        {
            distance.formatString=bearing.formatString="0.##";
            var pair=new VisualElement();pair.AddToClassList("order-pair");body.Add(pair);
            pair.Add(Text($"{NavalDisplayNames.Ship(ship)} → {NavalDisplayNames.Ship(reference)}","section-title"));
            ActionButton(pair,L(relative?"UseCurrentDistanceAndBearing":"UseCurrentDistance"),()=>
            {
                // The station is measured from the reference ship to the ship receiving the order.
                var (yards,azimuth)=MeasureUtils.MeasurePoint(reference.position,ship.position);
                distance.value=yards;
                if(relative)bearing.value=absolute.value?azimuth:MeasureUtils.NormalizeAngle(azimuth-reference.headingDeg);
                error.text="";
            }).name="orderUseCurrent";
        }
        body.Add(distance);
        var symmetric=new Toggle(L("SymmetricFormation")){name="orderSymmetric"};
        var modes=Enum.GetValues(typeof(RelativeFormationMode)).Cast<RelativeFormationMode>().ToList();
        var mode=new DropdownField(L("FormationPattern"),modes.Select(m=>NavalText.Instance.GetEnum(m)).ToList(),0){name="formationPattern"};
        if(relative){if(formation)body.Add(mode);body.Add(bearing);body.Add(absolute);if(formation)body.Add(symmetric);}
        if(relative&&formation)
        {
            void EnablePattern(){bool editable=modes[mode.index]!=RelativeFormationMode.KeepCurrentPosition;distance.SetEnabled(editable);bearing.SetEnabled(editable);symmetric.SetEnabled(editable);}
            mode.RegisterValueChangedCallback(_=>EnablePattern());EnablePattern();
        }
        else if(relative)body.Add(Text(L("ClearTheOptionToMeasureTheBearingFromTheReferenceShipSHeading")));
        body.Add(error);
        var title=reference!=null ? L(relative?"AdvancedRelative":"AdvancedFollow")
            : formation ? U(relative?"Ui.Arrange formation in relative bearing":"Ui.Arrange formation in follow chain")
            : L(relative?"EditRelativeParameter":"EditFollowParameter");
        var page=PushDialog(title,body);
        if(reference!=null)page.Actions.Q<Button>().text=L("Cancel");
        var apply=ActionButton(page.Actions,L("Apply"),()=>
        {
            try
            {
                if(!double.IsFinite(distance.value)||distance.value<=0||(relative&&!double.IsFinite(bearing.value)))throw new ArgumentException(Message("Enter a positive distance and a finite bearing.","正の距離と有効な方位を入力してください。","请输入正数间距和有效方位角。","請輸入正數間距和有效方位角。"));
                if(reference!=null && relative)Session.SetRelativeTarget(ship.objectId,reference.objectId,(distance.value,bearing.value,absolute.value));
                else if(reference!=null)Session.SetFollowTarget(ship.objectId,reference.objectId,distance.value);
                else if(kind=="FollowParameters")Session.SetFollowParameters(ship.objectId,distance.value);
                else if(kind=="RelativeParameters")Session.SetRelativeParameters(ship.objectId,distance.value,bearing.value,absolute.value);
                else if(kind=="FollowFormation")Session.ArrangeFollowFormation(ship.objectId,distance.value);
                else Session.ArrangeRelativeFormation(ship.objectId,new RelativeFormationRequest{mode=modes[mode.index],distanceYards=distance.value,angleDeg=bearing.value,absolute=absolute.value,isSymmetric=symmetric.value});
                CloseDialog();RefreshSelection(true);
            }
            catch(Exception e) when(e is ArgumentException or InvalidOperationException){error.text=e.Message;}
        });
        if(tutorial is FormationTutorial lesson)lesson.GuideDialog(ship,kind,reference,body,apply);
        if(reference!=null||formation)apply.Focus();
    }
    void OpenShipState(ShipLog ship)
    {
        if(ship!=null && Session.CanInspect(ship))
            OpenDossier(new(DossierKind.ShipState,ship.objectId,""));
    }
    public void OpenDossier(DossierReference reference)
    {
        if(reference?.Kind==DossierKind.Leader){OpenLeaderDossier(reference);return;}
        var snapshot=DossierSnapshotFactory.Create(Session,reference);if(snapshot==null)return;
        PushDialog(snapshot.Title,BuildDossierBody(snapshot),snapshot.Dispose,"large");
    }
    VisualElement BuildDossierBody(DossierSnapshot snapshot)
    {
        var body=new VisualElement();body.AddToClassList("grow");body.AddToClassList("dossier-body");
        if(!string.IsNullOrWhiteSpace(snapshot.Eyebrow))body.Add(Text(snapshot.Eyebrow,"dossier-eyebrow"));
        if(!string.IsNullOrWhiteSpace(snapshot.Subtitle))body.Add(Text(snapshot.Subtitle,"dossier-subtitle"));
        if(snapshot.Links.Count>0)
        {
            var links=new VisualElement();links.AddToClassList("toolbar");body.Add(links);
            foreach(var link in snapshot.Links)ActionButton(links,link.Label+": "+link.Value,()=>OpenDossier(link.Reference),link.Reference!=null).tooltip=link.UnavailableReason;
        }
        TabView tabs=null;
        if(snapshot.Tabs.Count>1){tabs=new TabView();tabs.AddToClassList("grow");body.Add(tabs);}
        void Show(DossierTabSnapshot tab)
        {
            // A virtualized table needs a bounded viewport and handles its own scrolling.
            bool tableTab=tab.Sections.Count==1 && tab.Sections[0].UseVirtualizedRows;
            VisualElement content=tableTab ? new VisualElement() : new ScrollView(ScrollViewMode.Vertical);
            content.AddToClassList("grow");content.AddToClassList("dossier-content");
            if(tabs!=null){var page=new Tab(tab.Title);tabs.Add(page);page.Add(content);}else body.Add(content);
            if(snapshot.WeaponDiagram!=null)content.Add(new NavalWeaponDiagram(snapshot.WeaponDiagram));
            foreach(var section in tab.Sections)
            {
                var heading=new VisualElement();heading.AddToClassList("dossier-section-heading");
                heading.Add(Text(section.Title,"dossier-eyebrow"));
                if(section.ArmorRows is { Count: > 0 })
                    AddDossierHelp(heading,"ArmorTypeHelpButton",L("ArmorHelp.Title"),()=>ShipClassHelp.Armor(snapshot.ArmorType));
                var rule=new VisualElement();rule.AddToClassList("dossier-rule");heading.Add(rule);content.Add(heading);
                if(section.ShowShipPlan&&snapshot.PlanBitmap!=null){var plan=new Image{image=snapshot.PlanBitmap,scaleMode=ScaleMode.ScaleToFit};plan.AddToClassList("dossier-plan");content.Add(plan);}
                var facts=new VisualElement();facts.AddToClassList("dossier-facts");content.Add(facts);
                foreach(var fact in section.Facts??Array.Empty<DossierFactSnapshot>())
                {
                    var cell=new VisualElement();cell.AddToClassList("dossier-fact");
                    if(fact.Help==null)cell.Add(Text(fact.Label,"fact-label"));
                    else
                    {
                        var caption=new VisualElement();caption.AddToClassList("fact-caption");cell.Add(caption);
                        caption.Add(Text(fact.Label,"fact-label"));
                        AddDossierHelp(caption,fact.Help.Topic+"HelpButton",L(fact.Help.Topic+"Help.Title"),()=>ShipClassHelp.Weapon(fact.Help));
                    }
                    cell.Add(Text(fact.Value,"fact-value"));facts.Add(cell);
                }
                if(section.ArmorRows!=null && section.ArmorRows.Count>0)
                {
                    var rows=section.ArmorRows.Select(a=>new[]{a.Location,a.ActualInches.ToString("0.##"),a.EffectiveInches.ToString("0.##")}).ToList();
                    var table=new MultiColumnListView();ConfigureTable(table,rows,new[]{L("Location"),L("ActualIn"),L("EffIn")},new[]{250f,170f,170f});table.AddToClassList("armor-table");content.Add(table);
                }
                if(section.HistoryChart!=null)content.Add(new NavalHistoryChart(section.HistoryChart));
                void AddRow(VisualElement host,DossierRowSnapshot row)
                {
                    var record=new VisualElement();record.AddToClassList("dossier-record");host.Add(record);
                    var line=new VisualElement();line.AddToClassList("dossier-record-line");record.Add(line);
                    line.Add(Text(row.Heading,"dossier-record-name"));
                    if(row.IsMarkdown){var prose=new VisualElement();prose.AddToClassList("dossier-record-summary");line.Add(prose);AddHistoricalText(prose,row.Summary+"\n"+row.Detail);}
                    else if(!string.IsNullOrWhiteSpace(row.Summary))line.Add(Text(row.Summary,"dossier-record-summary"));
                    if(row.Reference!=null)ActionButton(line,row.Reference.Name,()=>OpenDossier(row.Reference)).AddToClassList("dossier-inline-link");
                    if(!row.IsMarkdown&&!string.IsNullOrWhiteSpace(row.Detail))record.Add(Text(row.Detail,"dossier-record-detail"));
                }
                if(section.UseVirtualizedRows && section.Rows?.Count>0)
                {
                    var rows=section.Rows.Select(r=>new[]{r.Heading,r.Summary+" "+r.Detail}).ToList();
                    var list=new MultiColumnListView();ConfigureTable(list,rows,new[]{L("Time"),L("CombatLog")},new[]{150f,650f});
                    list.AddToClassList("dossier-log");content.Add(list);
                }
                else foreach(var row in section.Rows??Array.Empty<DossierRowSnapshot>())AddRow(content,row);
                if(!string.IsNullOrWhiteSpace(section.Note))content.Add(Text(section.Note));
            }
        }
        foreach(var tab in snapshot.Tabs)Show(tab);
        return body;
    }
    void AddDossierHelp(VisualElement parent,string name,string title,Func<ShipClassHelp> build)
    {
        var help=ActionButton(parent,"?",()=>
        {
            var reference=build();
            PushDialog(reference.Title,reference.Body,size:"large");
        });
        help.name=name;
        help.tooltip=title;
        help.AddToClassList("dossier-help-button");
    }
    static bool HasTorpedoMounts(ShipLog ship) =>
        ship.shipClass.torpedoSector.torpedoSettings.Count>0 && ship.torpedoSectorStatus.mountStatus.Count>0;

    static string BlockingShip(TorpedoLaneConflict conflict) =>
        conflict != null && EntityManager.Instance.GetOnMapShipLog(conflict.ShipId) is { } ship
            ? NavalDisplayNames.Ship(ship) : "";

    static IEnumerable<string> TorpedoBlockReasons(TorpedoFireBlock blocks, TorpedoLaneConflict conflict)
    {
        foreach (TorpedoFireBlock reason in Enum.GetValues(typeof(TorpedoFireBlock)))
        {
            if (reason == 0 || !blocks.HasFlag(reason)) continue;
            var text = U("Ui.TorpedoAnalysis." + reason);
            if (reason == TorpedoFireBlock.Unsafe && BlockingShip(conflict) is { Length: > 0 } name)
                text += " · " + name;
            yield return text;
        }
    }

    static string TorpedoReadiness(TorpedoFireBlock blocks, TorpedoLaneConflict conflict = null) =>
        blocks==TorpedoFireBlock.None?U("Ui.TorpedoAnalysis.Ready"):string.Join(" · ",TorpedoBlockReasons(blocks,conflict));
    public void OpenTorpedoAnalysis(ShipLog ship,ShipLog initialTarget=null)
    {
        if(!Session.CanInspect(ship))return;
        string T(string key,params object[] args)=>U("Ui.TorpedoAnalysis."+key,args);
        bool CanOrder()=>Session.Phase==BattlePhase.Running && Session.IsPlayerShip(ship)
            && ship.mapState==MapState.Deployed && ship.operationalState==ShipOperationalState.Operational;
        var body=new VisualElement();body.AddToClassList("grow");
        var summary=Text("");summary.name="torpedoSummary";body.Add(summary);
        var columns=new VisualElement();columns.AddToClassList("columns");body.Add(columns);
        var list=new ScrollView();list.AddToClassList("analysis-targets");columns.Add(list);
        var right=new VisualElement();right.AddToClassList("analysis-details");columns.Add(right);
        var options=new PopupField<TorpedoMountOption>{name="torpedoSetting"};
        var caption=options.Q<TextElement>(className:"unity-base-popup-field__text");
        string SettingLabel(TorpedoMountOption o)=>o==null?"":T("Option",o.MountNumber,o.Loaded,o.Evaluation.SpeedKnots,o.Evaluation.RangeYards);
        string SettingRow(TorpedoMountOption o)
        {
            // The popup scrolls horizontally by default. Break long rows between reasons.
            var row=SettingLabel(o);
            var separator="  —  ";
            void Append(string text)
            {
                var combined=row+separator+text;
                var size=caption.MeasureTextSize(combined,0,VisualElement.MeasureMode.Undefined,0,VisualElement.MeasureMode.Undefined);
                row=size.x>caption.contentRect.width?row+"\n"+text:combined;
                separator=" · ";
            }
            if(!CanOrder())Append(T("ReadOnly"));
            else if(o.Evaluation.CanFireManually)
            {
                var ready=T("Ready");
                if(options.panel.visualTree.customStyle.TryGetValue(new CustomStyleProperty<Color>("--ui-accent-hover"),out var color))
                    ready=$"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{ready}</color>";
                Append(ready);
            }
            foreach(var reason in TorpedoBlockReasons(o.Evaluation.ManualBlocks,o.Evaluation.Conflict))Append(reason);
            return row;
        }
        options.formatSelectedValueCallback=SettingLabel;
        options.formatListItemCallback=SettingRow;
        right.Add(options);
        var manual=Text("","analysis-status");manual.name="torpedoManual";right.Add(manual);
        var advice=Text("","analysis-status");advice.name="torpedoAdvice";right.Add(advice);
        var details=Text("","analysis-status");right.Add(details);
        var diagram=new NavalTorpedoDiagram();right.Add(diagram);
        var toolbar=new VisualElement();toolbar.AddToClassList("toolbar");right.Add(toolbar);
        ActionButton(toolbar,"−",()=>diagram.Zoom(.8f));ActionButton(toolbar,"+",()=>diagram.Zoom(1.25f));ActionButton(toolbar,T("Fit"),diagram.ResetView);
        toolbar.Add(Text(T("Notice"),"torpedo-view-hint"));
        var notice=Text("");notice.name="torpedoNotice";notice.AddToClassList("hidden");body.Add(notice);
        TorpedoAnalysisSnapshot snapshot=null;
        TorpedoTargetSnapshot selected=null;
        TorpedoMountOption option=null;
        Button active=null;
        var fire=new Button{name="torpedoFire",text=T("Fire")};
        fire.clicked+=()=>Execute(Fire);toolbar.Add(fire);
        string TargetRow(TorpedoTargetSnapshot target,TorpedoFireEvaluation evaluation)
        {
            var title=target.Name+(target.Assigned?" · "+T("Assigned"):"")+"\n";
            if(evaluation==null)return title+T("NoWeapon");
            if(evaluation.Blocks.HasFlag(TorpedoFireBlock.NoVisualContact))return title+T("NoVisualContact");
            return title+T("Row",evaluation.CurrentDistanceYards,evaluation.SpeedKnots,evaluation.RangeYards,
                evaluation.Score,evaluation.Threshold)+"\n"+TorpedoReadiness(CanOrder()?evaluation.ManualBlocks:evaluation.Blocks,evaluation.Conflict);
        }
        void ChooseOption()
        {
            if(selected==null||options.value==null)return;
            option=options.value;
            var e=option.Evaluation;
            active.text=TargetRow(selected,e);
            bool canOrder=CanOrder();
            fire.SetEnabled(canOrder && e.CanFireManually);
            fire.EnableInClassList("primary",fire.enabledSelf);
            manual.text=canOrder?T("Manual",TorpedoReadiness(e.ManualBlocks,e.Conflict)):T("ReadOnly");
            manual.EnableInClassList("analysis-ready",canOrder && e.CanFireManually);
            manual.EnableInClassList("analysis-blocked",canOrder && !e.CanFireManually);
            var reasons=e.Blocks & ~e.ManualBlocks;
            advice.text=T(e.CanFire?"AiFire":"AiHold")+(reasons==0?"":" · "+TorpedoReadiness(reasons));
            advice.EnableInClassList("analysis-warning",reasons!=0);
            details.text=e.HasSolution?T("Factors",e.TimeFactor,e.RangeFactor,e.Score,e.Threshold)+"\n"+
                T("Geometry",e.CurrentDistanceYards,e.InterceptionYards,e.ArrivalSeconds):"";
            if(e.Conflict is { } conflict)
                details.text+="\n"+T("Conflict",BlockingShip(conflict),conflict.Seconds,conflict.DistanceYards);
            details.style.display=e.HasSolution?DisplayStyle.Flex:DisplayStyle.None;
            if(e.Blocks.HasFlag(TorpedoFireBlock.NoVisualContact))diagram.style.visibility=Visibility.Hidden;
            else diagram.SetSelection(snapshot.Heading,selected,option,BlockingShip(e.Conflict));
        }
        void Choose(TorpedoTargetSnapshot target,Button button,TorpedoMountOption previous=null)
        {
            if(active!=null)
            {
                active.RemoveFromClassList("analysis-selected");
                active.text=TargetRow(selected,selected.Best?.Evaluation);
            }
            right.style.display=DisplayStyle.Flex;
            active=button;active.AddToClassList("analysis-selected");
            selected=target;
            var choice=previous==null?null:target.Options.FirstOrDefault(o=>o.MountId==previous.MountId
                && o.Evaluation.SpeedKnots==previous.Evaluation.SpeedKnots && o.Evaluation.RangeYards==previous.Evaluation.RangeYards);
            options.choices=target.Options.ToList();
            options.SetValueWithoutNotify(choice??target.Best);
            ChooseOption();
        }
        void Refresh(string targetId,TorpedoMountOption previous=null)
        {
            snapshot=TorpedoAnalysisSnapshot.Create(Session,ship);
            summary.text=T("AmmunitionSummary",snapshot.Remaining,snapshot.SalvoShots,snapshot.WaitSeconds);
            selected=null;option=null;active=null;fire.SetEnabled(false);list.Clear();
            var current=targetId==null?snapshot.Targets.FirstOrDefault():snapshot.Targets.FirstOrDefault(t=>t.Id==targetId);
            right.style.display=DisplayStyle.None;
            foreach(var target in snapshot.Targets)
            {
                var e=target.Best?.Evaluation;
                var button=new Button{text=TargetRow(target,e),userData=target.Id};
                button.SetEnabled(e!=null);
                button.clicked+=()=>Execute(()=>Choose(target,button));
                list.Add(button);
                if(target==current && e!=null)Choose(target,button,previous);
            }
            if(snapshot.Targets.Count==0)list.Add(Text(T("NoTargets")));
            if(active!=null)list.schedule.Execute(()=>{if(active!=null)list.ScrollTo(active);});
        }
        void Fire()
        {
            if(selected==null || option==null || !option.Evaluation.CanFireManually)return;
            var target=selected;var chosen=option;
            try
            {
                Session.LaunchTorpedoAtTarget(ship.objectId,target.Id,chosen.MountId,chosen.Evaluation.SpeedKnots,chosen.Evaluation.RangeYards);
                notice.text=T("Launched",target.Name,chosen.MountNumber,chosen.Evaluation.SpeedKnots);
                notice.RemoveFromClassList("analysis-blocked");notice.AddToClassList("analysis-ready");
            }
            catch(Exception e) when(e is ArgumentException or InvalidOperationException)
            {
                notice.text=T("Unavailable");
                notice.RemoveFromClassList("analysis-ready");notice.AddToClassList("analysis-blocked");
            }
            notice.RemoveFromClassList("hidden");
            Refresh(target.Id,chosen);
            RefreshSelection(true);
        }
        options.RegisterValueChangedCallback(_=>ChooseOption());
        Refresh(initialTarget?.objectId);
        PushDialog(T("Title")+" — "+snapshot.ShooterName,body,size:"large");
    }
    void OpenSettingsDialog() => ShowSettings(null);

    void ShowSettings(ScrollView previous)
    {
        var body=new ScrollView();body.AddToClassList("grow");
        var languageSource=Q<DropdownField>("language");var languageSetting=new DropdownField(U("Ui.Main.Language"),languageSource.choices,languageSource.index){name="settingsLanguage"};body.Add(languageSetting);
        var game = CurrentScreen == "archive" ? null : Session?.GameState;
        var mode = game?.scenarioState.leaderRules ?? PreferredLeaderRules(host != null);
        var leaderRules = LeaderRulesField(Message("Leader rules","指揮官能力ルール","将领能力规则","將領能力規則"), mode);
        body.Add(leaderRules);
        var immobileShips = ImmobileShipRuleField(game?.scenarioState.resolveImmobileShips ?? PreferredImmobileShipRule(host != null));
        body.Add(immobileShips);
        tooltips.AttachTooltip(immobileShips);
        var structuralDamage = StructuralDamageRuleField(game?.scenarioState.sinkOnStructuralDamage ?? StructuralDamageSinking);
        body.Add(structuralDamage);
        DropdownField moonlight = null;
        if (game != null)
        {
            moonlight = new DropdownField(Message("Moonlight","月明かり","月光","月光"), new()
            {
                Message("Automatic (astronomical)","自動（天文）","自动（按天象）","自動（按天象）"),
                Message("Moonlit","月明かりあり","有月光","有月光"),
                Message("Moonless","月明かりなし","无月光","無月光")
            }, (int)game.scenarioState.Moonlight) { name = "settingsMoonlight" };
            body.Add(moonlight);
        }
        var fog=new Toggle(U("Ui.Fog-of-War")){name="settingsFogOfWar",value=scenarioFogOfWar.value};body.Add(fog);
        var enemyTorpedoes=new Toggle(Message("Show enemy torpedoes","敵の魚雷を表示","显示敌方鱼雷","顯示敵方魚雷"))
            {name="settingsShowEnemyTorpedoes",value=World.ShowEnemyTorpedoes};
        body.Add(enemyTorpedoes);
        var debug=new Toggle(Message("Debug mode","デバッグモード","调试模式","除錯模式")){name="settingsDebug",value=debugMode};body.Add(debug);
        var rightDrag=RightDragPreference.CreateField(applyImmediately:false);body.Add(rightDrag);
        var scale=new Slider(Message("Ship scale","艦船倍率","舰船显示比例","艦船顯示比例"),1,12){value=Q<Slider>("scale").value};body.Add(scale);
        var coast=new DropdownField(L("MapDisplay"),Q<DropdownField>("coastline").choices,Q<DropdownField>("coastline").index);body.Add(coast);
        var music=new Toggle(Message("Music","音楽","音乐","音樂")){value=GameMusic.Tactical.Enabled};body.Add(music);
        var sound=new Toggle(Message("Sound effects","効果音","音效","音效")){value=audioPlayer.EffectsEnabled};body.Add(sound);
        var musicVolume=new Slider(Message("Music volume","音楽音量","音乐音量","音樂音量"),0,1){value=GameMusic.Tactical.Volume};body.Add(musicVolume);
        var soundVolume=new Slider(Message("Effects volume","効果音量","音效音量","音效音量"),0,1){value=audioPlayer.EffectsVolume};body.Add(soundVolume);
        var noPenetrationDamage=new Slider(U("Ui.No Penetration Damage Coef"),0,1){name="settingsNoPenetrationDamage",showInputField=true,value=(float)CoreParameter.Instance.noPenetrationDamageCoef};body.Add(noPenetrationDamage);
        var projectiles=new DropdownField(L("GunneryProjectileVisuals"),new(){NavalText.Instance.Get("None"),Message("Projectiles","砲弾","弹丸","彈丸"),Message("Projectiles and trails","砲弾と曳跡","弹丸与轨迹","彈丸與軌跡")},(int)World.ProjectileMode);body.Add(projectiles);
        var style=new DropdownField(U("Ui.Scene.Style"),new(){U("Ui.Scene.Color"),U("Ui.Scene.Wireframe"),U("Ui.Scene.Sketch"),U("Ui.Scene.LineArt")},World.SceneStyle);body.Add(style);
        var nightLighting=NightLightingPreference.CreateField(applyImmediately:false);body.Add(nightLighting);
        var shipPaint=NavalPaintPreferences.CreateField(applyImmediately:false);body.Add(shipPaint);
        body.Add(Portraits.CreateField("officerCardMode"));
        var hidePortrait=new Toggle(U("Ui.Portrait.HideHud")){name="hideHudLeaderPortrait",value=hideHudLeaderPortrait};
        body.Add(hidePortrait);
        var quality=new RadioButtonGroup(Message("3D officer texture quality","3D人物のテクスチャ品質","3D人物贴图画质","3D人物貼圖畫質"),
            new(){Message("High (100%)","高 (100%)","高 (100%)","高 (100%)"),Message("Low (50%)","低 (50%)","低 (50%)","低 (50%)")})
            {name="officerTextureQuality",value=cardPortraits.LowQuality?1:0};
        body.Add(quality);
        var cardOrder=new DropdownField(Message("Officer card order","人物カードの並び順","人物卡排序","人物卡排序"),
            new(){Message("Tonnage","排水量順","吨位排序","噸位排序"),Message("Order of battle","戦闘序列順","战斗序列排序","戰鬥序列排序")},
            (int)cardSort){name="officerCardSort"};body.Add(cardOrder);
        var prefix=new DropdownField(U("Ui.MapShipName.Prefix"),new(){U("Ui.MapShipName.None"),U("Ui.MapShipName.Classic"),U("Ui.MapShipName.Extended")},(int)shipNamePrefix);body.Add(prefix);
        var trim=new Toggle(U("Ui.MapShipName.Trim")){value=trimShipSuffix};body.Add(trim);
        var labels=new DropdownField(Message("Ship labels","艦名表示","舰名显示模式","艦名顯示模式"),new(){Message("Hide overlaps","重複を非表示","隐藏重叠","隱藏重疊"),Message("Always show","常に表示","总是显示","總是顯示"),Message("Local avoidance","近距離回避","简单避让","簡單避讓"),Message("Full avoidance","全域回避","完全避让","完全避讓")},shipLabelMode);body.Add(labels);
        var hideSmall=new Toggle(Message("Hide labels below pixel threshold","小さい艦の名前を非表示","按舰长像素阈值隐藏舰名","按艦長像素閾值隱藏艦名")){value=hideSmallShipLabels};body.Add(hideSmall);
        var minPixels=new FloatField(Message("Minimum ship length (px)","最小艦長 (px)","最小舰长（像素）","最小艦長（像素）")){value=shipLabelMinPixels};body.Add(minPixels);minPixels.SetEnabled(hideSmall.value);hideSmall.RegisterValueChangedCallback(e=>minPixels.SetEnabled(e.newValue));
        RuntimePipelineSettings.AddTo(body);
        body.Add(RuntimeErrors.LogFolderButton());
        if (previous != null)
        {
            // Recreate localized controls with the pending values from this same settings page.
            foreach (var (old, field) in previous.Children().Zip(body.Children(), (a,b)=>(a,b)))
            {
                switch (field)
                {
                    case Toggle t when old is Toggle source: t.value=source.value; break;
                    case FloatField f when old is FloatField source: f.value=source.value; break;
                    case Slider s when old is Slider source: s.value=source.value; break;
                    case RadioButtonGroup r when old is RadioButtonGroup source: r.value=source.value; break;
                    case DropdownField d when old is DropdownField source: d.index=source.index; break;
                }
            }
            var offset=previous.scrollOffset;
            body.schedule.Execute(()=>body.scrollOffset=offset);
        }
        languageSetting.RegisterValueChangedCallback(_ =>
        {
            // A nested change event can run after the dialog has already been rebuilt.
            languageSource.SetValueWithoutNotify(languageSetting.value);
            ApplyLanguage(languageSetting.index);
            pages.Pop();
            if (pages.Count>0 && pages.Peek().Body.name=="pauseMenu")
            {
                pages.Pop();
                OpenPause();
            }
            ShowSettings(body);
        });
        var page=PushDialog(L("Settings"),body,size:"medium");ActionButton(page.Actions,L("Apply"),()=>
        {
            var rules = (LeaderRuleMode)leaderRules.index;
            SetPreferredLeaderRules(host != null, rules);
            SetPreferredImmobileShipRule(host != null, immobileShips.value);
            StructuralDamageSinking = structuralDamage.value;
            if (game != null)
            {
                game.scenarioState.resolveImmobileShips = immobileShips.value;
                if (game.scenarioState.Moonlight != (MoonlightMode)moonlight.index)
                {
                    game.scenarioState.Moonlight = (MoonlightMode)moonlight.index;
                    game.RefreshVisualContacts();
                }
                game.scenarioState.immobileShipRuleChosen = true;
                game.scenarioState.sinkOnStructuralDamage = structuralDamage.value;
                game.scenarioState.structuralDamageRuleChosen = true;
                game.scenarioState.leaderRules = rules;
                game.scenarioState.leaderRulesChosen = true;
                game.PrepareLeaderInfluence();
            }
            if(scenarioFogOfWar.value!=fog.value)
            {
                scenarioFogOfWar.value=fog.value;
                if(CurrentScreen=="battle" && Session.Phase==BattlePhase.Running)
                {
                    Session.GameState.SetFogOfWar(fog.value);
                    World.OnVisibilityChanged();
                    Select(selection);
                    nextPanelRefresh=0;
                    RefreshBattleTable();
                }
            }
            World.ShowEnemyTorpedoes=enemyTorpedoes.value;
            if(debugMode!=debug.value)
            {
                debugMode=debug.value;
                if(CurrentScreen=="archive")Filter();
            }
            RightDragPreference.Enabled=rightDrag.value;
            Q<Slider>("scale").value=scale.value;
            Q<DropdownField>("coastline").value=coast.value;Q<Toggle>("music").value=music.value;Q<Toggle>("sound").value=sound.value;
            GameMusic.Tactical.Volume=musicVolume.value;audioPlayer.EffectsVolume=soundVolume.value;
            if(float.IsFinite(noPenetrationDamage.value))CoreParameter.Instance.noPenetrationDamageCoef=Mathf.Clamp01(noPenetrationDamage.value);
            World.ProjectileMode=(NavalCombat.Avalonia.Services.GunneryVisualMode)projectiles.index;World.SceneStyle=style.index;
            World.EnhanceNightLighting=NightLightingPreference.Enabled=nightLighting.value;
            NavalPaintPreferences.Mode=(NavalPaintMode)shipPaint.index;
            hideHudLeaderPortrait=hidePortrait.value;
            cardPortraits.SetBattleQuality(quality.value==1);
            cardSort=(OfficerCardSort)cardOrder.index;
            shipLabelMode=labels.index;hideSmallShipLabels=hideSmall.value;shipLabelMinPixels=float.IsFinite(minPixels.value)?Mathf.Max(0,minPixels.value):1.7f;
            shipNamePrefix=(ShipNamePrefixMode)prefix.index;trimShipSuffix=trim.value;SaveDisplaySettings();CloseDialog();LocalizeHud();
        }).AddToClassList("primary");
    }
}
}
