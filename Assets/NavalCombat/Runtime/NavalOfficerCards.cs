using CoreUtils;
using NavalCombat.Avalonia.Resources;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    enum OfficerCardSort { Tonnage, OrderOfBattle }

    sealed class OfficerCommand
    {
        public ShipGroup Group;
        public int Depth;
        public Button Button;
        public VisualElement Divider, Captains;
        public readonly List<(ShipGroup group,List<ShipLog> ships)> CaptainGroups=new();
    }

    VisualElement officerFooter;
    ScrollView officerScroll;
    NavalLeaderPortraitCache cardPortraits;
    readonly List<OfficerCommand> cardCommands=new();
    readonly Dictionary<string,(string roles,ShipLog station)> officerRoles=new();
    readonly List<(Leader leader, Button button, Label fallback, OfficerCommand captainOf,bool useSpyglass)> officerCards=new();
    string selectedCardId,expandedCommandId;
    OfficerCardSort cardSort;
    bool officerCardsDirty=true;
    float cardHeight;

    void SetupOfficerCards(VisualElement log)
    {
        officerFooter=new VisualElement{name="officerFooter",pickingMode=PickingMode.Ignore};
        officerFooter.AddToClassList("hud-overlay");
        battleScreen.Add(officerFooter);
        officerFooter.Add(log);
        officerScroll=new ScrollView(ScrollViewMode.Horizontal){name="officerCards",
            verticalScrollerVisibility=ScrollerVisibility.Hidden,horizontalScrollerVisibility=ScrollerVisibility.Auto};
        // Empty layout surfaces let the map receive input. Cards and the scroller remain pickable.
        officerScroll.pickingMode=PickingMode.Ignore;
        officerScroll.contentViewport.parent.pickingMode=PickingMode.Ignore;
        officerScroll.contentViewport.pickingMode=PickingMode.Ignore;
        officerScroll.contentContainer.pickingMode=PickingMode.Ignore;
        officerFooter.Add(officerScroll);
        officerFooter.RegisterCallback<GeometryChangedEvent>(e=>{
            touchToggle.style.bottom=e.newRect.height+12;
            touchActions.style.bottom=e.newRect.height+68;
        });
        cardPortraits=GetComponent<NavalLeaderPortraitCache>()??gameObject.AddComponent<NavalLeaderPortraitCache>();
        officerScroll.schedule.Execute(UpdateCardImages).Every(120);
    }

    void ClearOfficerCards()
    {
        selectedCardId=null;
        expandedCommandId=null;
        officerCards.Clear();
        cardCommands.Clear();
        officerRoles.Clear();
        officerScroll.Clear();
        officerScroll.scrollOffset=Vector2.zero;
        cardPortraits.ClearCardModels();
        officerCardsDirty=true;
    }

    void LayoutOfficerCards(float right,float height)
    {
        officerFooter.style.right=right;
        if(CurrentScreen!="battle" || Session==null)return;
        var bar=officerScroll.horizontalScroller;
        float barHeight=bar.resolvedStyle.display==DisplayStyle.None?0:bar.layout.height;
        if(float.IsFinite(barHeight))officerScroll.style.height=height+barHeight;
        if(cardHeight!=height)
        {
            cardHeight=height;
            foreach(var card in officerCards)SizeOfficerCard(card.button);
        }
        if(officerCardsDirty)RebuildOfficerCards();
    }

    void SizeOfficerCard(Button card)
    {
        card.style.width=cardHeight*.8f;
        card.style.height=cardHeight;
    }

    static double ShipTonnage(ShipLog ship)=>ship.shipClass?.displacementTons??0;

    void RebuildOfficerCards()
    {
        officerCardsDirty=false;
        bool byTonnage=cardSort==OfficerCardSort.Tonnage;
        officerScroll.EnableInClassList("officer-oob-order",!byTonnage);
        officerScroll.Clear();
        officerCards.Clear();
        cardCommands.Clear();
        officerRoles.Clear();
        var posts=new List<(Leader leader,ShipGroup group,int depth,int order)>();
        void Visit(ShipGroup group,int depth)
        {
            if(!InTutorialRoster(group))return;
            var leader=CommandLeader(group);
            if(leader!=null)posts.Add((leader,group,depth,posts.Count));
            foreach(var child in group.GetChildren().OfType<ShipGroup>())Visit(child,depth+1);
        }
        foreach(var rootGroup in Session.RootGroups.Where(Session.IsPlayerSideMember))Visit(rootGroup,0);
        var byOfficer=posts.ToLookup(p=>p.leader.objectId);
        var embarked=Session.GameState.shipLogs.Where(Session.IsPlayerSideMember)
            .SelectMany(ship=>ship.embarkedLeaders.Select(post=>(ship,post))).ToLookup(p=>p.post.leaderObjectId);
        var rankedOfficers=byOfficer.Select(held=>(
            primary:held.OrderBy(p=>p.depth).First(),
            tonnage:byTonnage?held.SelectMany(p=>p.group.Walk<ShipLog>()).Distinct().Sum(ShipTonnage):0));
        foreach(var (primary,_) in rankedOfficers.OrderByDescending(p=>p.tonnage).ThenBy(p=>p.primary.order))
        {
            var id=primary.leader.objectId;
            var command=new OfficerCommand{Group=primary.group,Depth=primary.depth};
            var titles=new List<string>();
            var seenCaptains=new HashSet<string>();
            var assignments=embarked[id];
            foreach(var held in byOfficer[id].OrderBy(p=>p.depth))
            {
                var assignment=assignments.FirstOrDefault(p=>p.post.post==LeaderPost.Commander && p.post.commandObjectId==held.group.objectId);
                titles.Add(assignment.post!=null?PostTitle(assignment.ship,assignment.post):
                    held.group.GetMemberName()+" "+Message("Commander","司令官","司令","司令"));
                var directShips=held.group.GetChildren().OfType<ShipLog>().Where(s=>
                    commandOfficers.TryGetValue(s.objectId,out var captain) && !byOfficer.Contains(captain.leader.objectId)
                    && seenCaptains.Add(captain.leader.objectId));
                var ships=(byTonnage?directShips.OrderByDescending(ShipTonnage):directShips).ToList();
                if(ships.Count>0)command.CaptainGroups.Add((held.group,ships));
            }
            titles.AddRange(assignments.Where(p=>p.post.post!=LeaderPost.Commander)
                .OrderBy(p=>p.post.GetDisplayPriority()).Select(p=>PostTitle(p.ship,p.post)));
            var station=assignments.FirstOrDefault(p=>p.post.commandObjectId==primary.group.objectId).ship??assignments.FirstOrDefault().ship;
            officerRoles[id]=(string.Join(" · ",titles.Distinct()),station);
            AddCommandRow(command,primary.leader,station);
        }
        UpdateCommandRows();
        officerScroll.style.display=cardCommands.Count==0?DisplayStyle.None:DisplayStyle.Flex;
    }

    void AddCommandRow(OfficerCommand command,Leader commander,ShipLog station)
    {
        var row=new VisualElement{pickingMode=PickingMode.Ignore};
        row.AddToClassList("officer-command-row");
        officerScroll.Add(row);
        var group=command.Group;
        command.Divider=new VisualElement{pickingMode=PickingMode.Ignore};
        command.Captains=new VisualElement{pickingMode=PickingMode.Ignore};
        cardCommands.Add(command);
        command.Divider.AddToClassList("officer-divider");
        row.Add(command.Divider);
        command.Button=AddOfficerCard(row,commander,group,station,()=>
        {
            var button=command.Button;
            float offset=button.worldBound.xMin-officerScroll.contentViewport.worldBound.xMin;
            if(selectedCardId==group.objectId && command.CaptainGroups.Count>0)
                expandedCommandId=expandedCommandId==group.objectId?null:group.objectId;
            else if(expandedCommandId!=group.objectId)
                expandedCommandId=null;
            SelectCardOfficer(commander,(IShipGroupMember)station??group,group.objectId);
            UpdateCommandRows();
            button.schedule.Execute(()=>
            {
                var viewport=officerScroll.contentViewport.worldBound;
                float room=viewport.width-button.layout.width*(expandedCommandId==group.objectId?2:1)-6;
                float target=Mathf.Clamp(offset,0,Mathf.Max(0,room));
                officerScroll.horizontalScroller.value+=button.worldBound.xMin-viewport.xMin-target;
            });
        });
        command.Button.tooltip=officerRoles[commander.objectId].roles+"\n"+commander.name.GetMergedName();
        command.Captains.AddToClassList("officer-captains");
        row.Add(command.Captains);
    }

    void UpdateCommandRows()
    {
        int captainDepth=cardCommands.Count==0?0:cardCommands.Max(c=>c.Depth)+1;
        int previousDepth=0;
        foreach(var command in cardCommands)
        {
            int ascent=previousDepth-command.Depth;
            command.Divider.style.display=cardSort==OfficerCardSort.OrderOfBattle && ascent>0?DisplayStyle.Flex:DisplayStyle.None;
            command.Divider.style.width=Math.Max(0,ascent)*2;
            bool expanded=expandedCommandId==command.Group.objectId;
            command.Button.EnableInClassList("officer-expanded",expanded);
            command.Captains.style.display=expanded?DisplayStyle.Flex:DisplayStyle.None;
            if(expanded && command.Captains.childCount==0)
            {
                foreach(var (group,ships) in command.CaptainGroups)
                {
                    if(command.CaptainGroups.Count>1)
                    {
                        var heading=new Label(group.GetMemberName()){pickingMode=PickingMode.Ignore};
                        heading.AddToClassList("officer-command-label");
                        command.Captains.Add(heading);
                    }
                    foreach(var ship in ships)
                    {
                        var captain=commandOfficers[ship.objectId];
                        AddOfficerCard(command.Captains,captain.leader,ship,captain.ship,()=>SelectCardOfficer(captain.leader,captain.ship,ship.objectId),command);
                    }
                }
            }
            previousDepth=expanded?captainDepth:command.Depth;
        }
    }

    Button AddOfficerCard(VisualElement parent,Leader leader,IShipGroupMember command,ShipLog station,Action click,OfficerCommand captainOf=null)
    {
        var name=leader.name.GetMergedName();
        var button=new Button(click){name=command.objectId,userData=leader,tooltip=command.GetMemberName()+"\n"+name};
        button.AddToClassList("officer-card");
        SizeOfficerCard(button);
        var fallback=new Label(name){pickingMode=PickingMode.Ignore};
        fallback.style.display=DisplayStyle.None;
        button.Add(fallback);
        var acronym=NavalMapShipNames.ShipTypeAcronym(station?.shipClass,shipNamePrefix);
        if(!string.IsNullOrEmpty(acronym))
        {
            var shipType=new Label(acronym){pickingMode=PickingMode.Ignore};
            shipType.AddToClassList("officer-ship-type");
            button.Add(shipType);
        }
        parent.Add(button);
        officerCards.Add((leader,button,fallback,captainOf,station?.shipClass?.country==Country.China));
        return button;
    }

    void SelectCardOfficer(Leader leader,IShipGroupMember member,string cardId)
    {
        Select(member);
        if(SelectedShip is {} ship && ship.IsOnMap())
        {
            if(World.ViewMode!="Bridge")World.CenterOn(ship);
            else if(World.BridgeObserverId!=ship.objectId)
            {
                if(World.BridgeTargetId==ship.objectId)World.BridgeTargetId=null;
                World.SetMode("Bridge");
            }
        }
        selectedCardId=cardId;
        previewLeaderShipId=SelectedShip?.objectId;
        previewLeaderId=leader.objectId;
        UpdateHudPreview();
    }

    void UpdateCardImages()
    {
        if(CurrentScreen!="battle" || modal || busy)return;
        var visible=officerScroll.contentViewport.worldBound;
        foreach(var card in officerCards)
        {
            if(card.captainOf!=null && card.captainOf.Group.objectId!=expandedCommandId)continue;
            if(!visible.Overlaps(card.button.worldBound))continue;
            var texture=cardPortraits.CardImage(card.leader,Portraits.Mode,out bool loading,card.useSpyglass);
            card.button.style.backgroundImage=texture switch
            {
                Texture2D photo=>new StyleBackground(photo),
                RenderTexture frame=>new StyleBackground(Background.FromRenderTexture(frame)),
                _=>StyleKeyword.None
            };
            card.fallback.style.display=texture==null && !loading?DisplayStyle.Flex:DisplayStyle.None;
            card.button.EnableInClassList("officer-selected",selectedCardId!=null
                ? selectedCardId==card.button.name : previewLeaderId==card.leader.objectId);
        }
    }
}
}
