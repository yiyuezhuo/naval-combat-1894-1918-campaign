using CoreUtils;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    VisualElement leaderPreview;
    NavalLeaderPortraitView hudLeaderPortrait;
    string previewLeaderId,previewLeaderShipId;

    List<Leader> LeadersAboard(ShipLog ship) => ship?.embarkedLeaders?
        .OrderBy(entry=>entry.GetDisplayPriority()).ThenBy(entry=>entry.GetCommandDepth())
        .Select(entry=>EntityManager.Instance.Get<Leader>(entry.leaderObjectId))
        .Where(leader=>leader!=null).GroupBy(leader=>leader.objectId).Select(group=>group.First()).ToList()??new();

    string LeaderPosition(ShipLog ship,Leader leader)
    {
        if(ship==null||leader==null)return "";
        return string.Join(" · ",ship.embarkedLeaders.Where(entry=>entry.leaderObjectId==leader.objectId).OrderBy(entry=>entry.GetDisplayPriority()).ThenBy(entry=>entry.GetCommandDepth()).Select(entry=>PostTitle(ship,entry)).Distinct());
    }

    string PostTitle(ShipLog ship,EmbarkedLeader entry)
    {
        if(entry.title!=null)return entry.title.GetMergedName();
        var command=EntityManager.Instance.Get<IShipGroupMember>(entry.commandObjectId);
        var title=entry.post switch
        {
            LeaderPost.Captain=>Message("Captain","艦長","舰长","艦長"),
            LeaderPost.ExecutiveOfficer=>Message("Executive Officer","副長","副舰长","副艦長"),
            LeaderPost.DeputyCommander=>Message("Deputy Commander","副司令官","副司令","副司令"),
            LeaderPost.ChiefOfStaff=>Message("Chief of Staff","参謀長","参谋长","參謀長"),
            LeaderPost.StaffOfficer=>Message("Staff Officer","参謀","参谋","參謀"),
            LeaderPost.VisitingOfficial=>Message("Visiting Official","来訪高官","来访官员","來訪官員"),
            _=>Message("Commander","司令官","司令","司令")
        };
        return (command?.GetMemberName()??ship.GetMemberName())+" "+title;
    }

    void LocalizePortrait(NavalLeaderPortraitView view) => view.Localize(
        Message("Previous leader","前の指揮官","上一位人物","上一位人物"),Message("Next leader","次の指揮官","下一位人物","下一位人物"));

    void SetupLeaderPreview()
    {
        hudLeaderPortrait=new NavalLeaderPortraitView(this,Portraits,()=>CycleHudLeader(-1),()=>CycleHudLeader(1),topAlignedPhotos:true);
        leaderPreview=hudLeaderPortrait.Root;leaderPreview.name="leaderPreview";leaderPreview.AddToClassList("hud-overlay");
        hudLeaderPortrait.Mode.name="leaderPreviewMode";
        mapInput.Add(leaderPreview);
    }

    void CycleHudLeader(int direction)
    {
        var leaders=LeadersAboard(SelectedShip);
        if(leaders.Count==0)return;
        selectedCardId=null;
        int index=Mathf.Max(0,leaders.FindIndex(leader=>leader.objectId==previewLeaderId));
        previewLeaderId=leaders[(index+direction+leaders.Count)%leaders.Count].objectId;
        UpdateHudPreview();
    }

    void LocalizeLeaderPreview(){if(hudLeaderPortrait!=null)LocalizePortrait(hudLeaderPortrait);}

    float HudPreviewSize()=>Mathf.Min(Mathf.Clamp(root.layout.height*.32f,120,280),root.layout.width*.31f);

    (bool shown,float right,float width,float height) leaderLayout;
    void UpdateLeaderPreview(bool shipVisible,float size)
    {
        if(hudLeaderPortrait==null)return;
        var ship=IsSelectedContact?null:SelectedShip;
        var leaders=LeadersAboard(ship);
        if(previewLeaderShipId!=ship?.objectId){previewLeaderShipId=ship?.objectId;previewLeaderId=null;}
        var leader=selection is ShipGroup group?CommandLeader(group):
            leaders.FirstOrDefault(value=>value.objectId==previewLeaderId)??leaders.FirstOrDefault();
        previewLeaderId=leader?.objectId;
        if (hideHudLeaderPortrait) leader=null;
        hudLeaderPortrait.SetSuspended(modal || hideHudLeaderPortrait);
        var station=ship;
        if(selection is ShipGroup && commandOfficers.TryGetValue(selection.objectId,out var aboard))station=aboard.ship;
        string role;
        if(leader!=null && officerRoles.TryGetValue(leader.objectId,out var officer))
        {
            role=officer.roles;
            station??=officer.station;
        }
        else
        {
            role=selection is ShipGroup command?command.GetMemberName():LeaderPosition(ship,leader);
        }
        hudLeaderPortrait.SetLeader(leader,role,leaders.Count>1,station?.shipClass?.country==Country.China);
        bool visible=hudLeaderPortrait.ReserveSpace;
        float mapRight=mapInput.worldBound.xMax;
        float right=shipVisible?Mathf.Max(8,mapRight-previewSquare.worldBound.xMin)+4:8;
        if(float.IsNaN(right))right=size+12;
        float width=visible?size*.8f:leaders.Count>1?170:110;
        float height=visible?size:22;
        if(leaderLayout!=(leader!=null,right,width,height))
        {
            leaderLayout=(leader!=null,right,width,height);
            leaderPreview.style.display=leader!=null?DisplayStyle.Flex:DisplayStyle.None;
            leaderPreview.style.right=right;
            leaderPreview.style.width=width;
            leaderPreview.style.height=height;
        }
        float previewLeft=leader!=null?mapRight-right-width:
            shipVisible?previewSquare.worldBound.xMin:mapRight-8;
        float footerRight=battleScreen.worldBound.xMax-previewLeft+8;
        if(float.IsFinite(footerRight))LayoutOfficerCards(Mathf.Max(8,footerRight),size*.45f);
        World.ViewCamera.cullingMask&=~(1<<NavalLeaderStage.Layer);
    }

    void DisposeLeaderPreview()=>hudLeaderPortrait?.Dispose();
}
}
