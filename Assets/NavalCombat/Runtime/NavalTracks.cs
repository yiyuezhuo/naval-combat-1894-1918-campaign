using CoreUtils;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalWorld
{
    readonly Dictionary<string,LineRenderer> tracks=new();
    readonly HashSet<string> staticTrackLeaders=new();
    public bool HasTrack(string id)=>tracks.ContainsKey(id);
    public bool IsStaticTrackLeader(string id)=>staticTrackLeaders.Contains(id);
    public void ClearTracks()
    {
        foreach(var line in tracks.Values){line.gameObject.SetActive(false);Destroy(line.gameObject);}
        tracks.Clear();TrackTimes.Clear();
    }
    long trackMidnightUtcTicks;
    void ResetTracks()
    {
        ClearTracks();staticTrackLeaders.Clear();
        // All ships share a local clock, with an uninterrupted interval across midnight.
        var state=Session.GameState.scenarioState;
        var start=state.beginDateTime==default?state.dateTime:state.beginDateTime;
        trackMidnightUtcTicks=Session.ToScenarioTime(start).Date.Ticks-Session.TimeZoneOffset.Ticks;
        foreach(var ship in Session.GameState.shipLogs)
        {
            var parent=((IShipGroupMember)ship).GetParentGroup();
            if(parent?.Walk<ShipLog>().FirstOrDefault()==ship)staticTrackLeaders.Add(ship.objectId);
        }
    }
    public void SetTrack(ShipLog ship,bool enabled)
    {
        if(!enabled)
        {
            if(tracks.Remove(ship.objectId,out var old)){old.gameObject.SetActive(false);Destroy(old.gameObject);}
            return;
        }
        if(tracks.ContainsKey(ship.objectId))return;
        var go=new GameObject("Track "+ship.objectId,typeof(LineRenderer));go.transform.SetParent(lineRoot,false);go.layer=ChartOverlayLayer;
        var line=go.GetComponent<LineRenderer>();line.sharedMaterial=lineMaterial;line.useWorldSpace=true;
        var color=IsBlueSide(ship)?new Color(.35f,.75f,1f):new Color(1f,.45f,.3f);
        line.startColor=line.endColor=color;line.positionCount=0;tracks.Add(ship.objectId,line);
    }
    internal bool ShowTrackTimes;
    internal int TrackTimeMinutes=5;
    internal readonly List<(Vector3 position,DateTime time,bool friendly)> TrackTimes=new();
    void UpdateTracks()
    {
        TrackTimes.Clear();
        foreach(var pair in tracks)
        {
            var ship=EntityManager.Instance.Get<ShipLog>(pair.Key);var line=pair.Value;
            if(ship==null || !Session.CanDisplay(ship)){line.gameObject.SetActive(false);line.positionCount=0;continue;}
            bool contact=Session.IsContact(ship);
            int first=0;
            if(contact)
            {
                var since=Session.GameState.ContactSince(Session.PlayerRootGroupId,ship);
                first=ship.timeLocLogs.FindIndex(point=>point.time>=since);
                if(first<0)first=ship.timeLocLogs.Count;
            }
            int count=ship.timeLocLogs.Count-first;bool append=ship.IsOnMap();
            while(count>0&&ship.timeLocLogs[first+count-1].time>displayTime)count--;
            line.gameObject.SetActive(ViewMode!="Bridge"&&count+(append?1:0)>1);
            line.startColor=line.endColor=OverlayColor(line.startColor);
            line.startWidth=line.endWidth=Mathf.Max(.5f,OverlayMetersPerPixel(DisplayPosition(ship))*1.5f);
            int pointCount=count+(append?1:0);
            if(contact || line.positionCount!=pointCount)
            {
                line.positionCount=pointCount;
                for(int i=0;i<count;i++)
                {
                    var point=ship.timeLocLogs[first+i];line.SetPosition(i,Project(point.latDeg,point.lonDeg)+Vector3.up*3);
                }
            }
            if(append)line.SetPosition(count,DisplayPosition(ship)+Vector3.up*3);
            if(!ShowTrackTimes || !line.gameObject.activeSelf)continue;

            // Read only the plotted segment, after contact and playback filtering.
            bool friendly=IsBlueSide(ship);
            for(int i=count-1;i>=0;i--)
            {
                var time=ship.timeLocLogs[first+i].time;
                long minute=(time.Ticks-trackMidnightUtcTicks)/TimeSpan.TicksPerMinute;
                if(minute%TrackTimeMinutes==0)
                    TrackTimes.Add((line.GetPosition(i),Session.ToScenarioTime(time).DateTime,friendly));
            }
        }
    }
}
public sealed partial class NavalGame
{
    float trackMinTons;
    bool trackDynamicLeaders,trackStaticLeaders;
    readonly List<Label> trackTimeLabels=new();

    void UpdateTrackTimes(VisualElement viewport,Rect area,List<Rect> occupied)
    {
        int used=0;
        foreach(var mark in World.TrackTimes)
        {
            var p=World.ViewCamera.WorldToScreenPoint(mark.position);
            if(p.z<=0)continue;
            var local=viewport.WorldToLocal(RuntimePanelUtils.ScreenToPanel(root.panel,new Vector2(p.x,Screen.height-p.y)));
            if(!area.Contains(local))continue;
            // Leave room for both the label and its dot. Ship names take priority.
            var bounds=new Rect(local.x-22,local.y-24,44,27);
            bool below=!Fits(bounds);
            if(below){bounds.y=local.y-3;if(!Fits(bounds))continue;}
            occupied.Add(bounds);
            if(used==trackTimeLabels.Count)
            {
                var label=new Label{pickingMode=PickingMode.Ignore};
                label.AddToClassList("track-time");
                var dot=new VisualElement{pickingMode=PickingMode.Ignore};
                dot.AddToClassList("track-time-dot");label.Add(dot);
                viewport.Insert(0,label);trackTimeLabels.Add(label);
            }
            var stamp=trackTimeLabels[used++];
            if(stamp.userData is not DateTime time || time!=mark.time)
            {
                stamp.userData=mark.time;
                stamp.text=mark.time.ToString("HH:mm",System.Globalization.CultureInfo.InvariantCulture);
            }
            stamp.EnableInClassList("hidden",false);
            stamp.EnableInClassList("friendly",mark.friendly);
            stamp.EnableInClassList("below",below);
            stamp.style.translate=new Translate(local.x-21,local.y+(below?6:-23));
        }
        for(int i=used;i<trackTimeLabels.Count;i++)trackTimeLabels[i].AddToClassList("hidden");

        bool Fits(Rect bounds)
        {
            if(bounds.xMin<area.xMin||bounds.xMax>area.xMax||bounds.yMin<area.yMin||bounds.yMax>area.yMax)return false;
            foreach(var other in occupied)if(other.Overlaps(bounds))return false;
            return true;
        }
    }
    string TracksTitle()=>Message("Tracks","航跡図","航迹图","航跡圖");
    void OpenTracks()
    {
        if(Session?.GameState==null)return;
        var body=new VisualElement();body.AddToClassList("grow");
        var tons=new FloatField(Message("Minimum tonnage (≥)","最低排水量 (≥)","最低吨位（≥）","最低噸位（≥）")){value=trackMinTons};body.Add(tons);
        var dynamicLeaders=new Toggle(Message("Dynamic formation leaders (Independent)","動的編成の先頭艦（独立）","动态编制领舰（Independent）","動態編制領艦（Independent）")){value=trackDynamicLeaders};body.Add(dynamicLeaders);
        var staticLeaders=new Toggle(Message("Pre-battle OOB leaders","戦闘前編成の先頭艦","静态编制领舰（战前 OOB）","靜態編制領艦（戰前 OOB）")){value=trackStaticLeaders};body.Add(staticLeaders);
        var timeRow=new VisualElement();timeRow.AddToClassList("track-time-options");body.Add(timeRow);
        var times=new Toggle(Message("Show timestamps","時刻を表示","显示时间戳","顯示時間戳")){name="trackTimes",value=World.ShowTrackTimes};
        var interval=new IntegerField(Message("Interval (min)","間隔（分）","间隔（分钟）","間隔（分鐘）")){name="trackTimeMinutes",value=World.TrackTimeMinutes,isDelayed=true};
        interval.SetEnabled(World.ShowTrackTimes);
        times.RegisterValueChangedCallback(e=>{World.ShowTrackTimes=e.newValue;interval.SetEnabled(World.ShowTrackTimes);});
        interval.RegisterValueChangedCallback(e=>{World.TrackTimeMinutes=Math.Max(1,e.newValue);interval.SetValueWithoutNotify(World.TrackTimeMinutes);});
        timeRow.Add(times);timeRow.Add(interval);
        var controls=new VisualElement();controls.AddToClassList("toolbar");body.Add(controls);
        var ships=Session.GameState.shipLogs.Where(Session.CanDisplay).ToList();
        var list=new ListView{itemsSource=ships,virtualizationMethod=CollectionVirtualizationMethod.DynamicHeight,selectionType=SelectionType.None};list.AddToClassList("grow");
        list.makeItem=()=>
        {
            var toggle=new Toggle();toggle.style.minHeight=40;toggle.RegisterValueChangedCallback(e=>{if(toggle.userData is ShipLog ship)World.SetTrack(ship,e.newValue);});return toggle;
        };
        list.bindItem=(element,i)=>
        {
            var ship=ships[i];var toggle=(Toggle)element;toggle.userData=ship;
            toggle.label=$"{ship.GetMemberName()} · {ship.shipClass.displacementTons:0} t";
            toggle.SetValueWithoutNotify(World.HasTrack(ship.objectId));
        };
        ActionButton(controls,Message("Draw matching tracks","条件に合う航跡を描画","批量绘制航迹","批次繪製航跡"),()=>
        {
            trackMinTons=float.IsFinite(tons.value)?Mathf.Max(0,tons.value):0;tons.SetValueWithoutNotify(trackMinTons);
            trackDynamicLeaders=dynamicLeaders.value;trackStaticLeaders=staticLeaders.value;
            foreach(var ship in ships)
                if((!Session.IsContact(ship)||!trackDynamicLeaders&&!trackStaticLeaders)&&ship.shipClass.displacementTons>=trackMinTons&&(!trackDynamicLeaders||ship.GetEffectiveControlMode()==ControlMode.Independent)&&(!trackStaticLeaders||World.IsStaticTrackLeader(ship.objectId)))World.SetTrack(ship,true);
            list.RefreshItems();
        });
        ActionButton(controls,Message("Clear all tracks","全航跡を消去","清除所有航迹","清除所有航跡"),()=>{World.ClearTracks();list.RefreshItems();});
        body.Add(Text(Message("Checked ships have tracks enabled. Batch filters are combined; existing tracks remain.","チェックした艦の航跡を表示。条件はすべて適用され、既存の航跡は残ります。","勾选舰艇以绘制航迹，取消勾选以移除。批量筛选同时满足所选条件，保留已有航迹。","勾選艦艇以繪製航跡，取消勾選以移除。批次篩選同時滿足所選條件，保留已有航跡。")));
        body.Add(list);PushDialog(TracksTitle(),body,size:"large");
    }
}
}
