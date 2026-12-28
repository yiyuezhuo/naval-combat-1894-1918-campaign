using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    readonly Dictionary<ShipLog,Image> wreckPins=new();
    readonly List<ShipLog> visibleWrecks=new();
    ShipLog hoveredWreck;
    Label wreckHint;

    void ClearWreckMarkers()
    {
        foreach(var pin in wreckPins.Values)pin.RemoveFromHierarchy();
        wreckPins.Clear();
        visibleWrecks.Clear();
        hoveredWreck=null;
        wreckHint?.RemoveFromHierarchy();
        wreckHint=null;
    }

    Vector2 PlaceWreckPin(ShipLog ship,Vector2 point,Rect area,List<Rect> occupied)
    {
        if(!wreckPins.TryGetValue(ship,out var pin))
        {
            pin=new Image{vectorImage=Resources.Load<VectorImage>("Naval/HudIcons/report"),pickingMode=PickingMode.Ignore};
            pin.AddToClassList("wreck-pin");
            var stem=new VisualElement{pickingMode=PickingMode.Ignore};
            stem.AddToClassList("wreck-stem");
            var dot=new VisualElement{pickingMode=PickingMode.Ignore};
            dot.AddToClassList("wreck-dot");
            stem.Add(dot);
            pin.Add(stem);
            mapInput.Insert(0,pin);
            wreckPins.Add(ship,pin);
        }
        var bounds=new Rect(point.x-12,point.y-42,24,24);
        bool below=point.y+42<=area.yMax && (bounds.yMin<area.yMin || occupied.Any(r=>r.Overlaps(bounds)));
        if(below)bounds.y=point.y+18;
        pin.RemoveFromClassList("hidden");
        pin.EnableInClassList("below",below);
        pin.EnableInClassList("friendly",World.IsBlueSide(ship));
        pin.style.translate=new Translate(bounds.x,bounds.y);
        occupied.Add(bounds);
        return bounds.center;
    }

    // Keep wrecks out of NavalWorld.Pick, which also supplies targets for orders.
    ShipLog PickWreck(Vector2 panel,bool touch)
    {
        if(!World.ShowSunkenShips || World.OnDeck || visibleWrecks.Count==0)return null;
        var screen=PanelToScreen(panel);
        float radius=touch?TouchPickRadius(panel):0;
        ShipLog nearest=null;
        float best=float.PositiveInfinity;
        foreach(var ship in visibleWrecks)
        {
            if(!NavalWorld.IsSunkenShip(ship) || !Session.CanDisplay(ship))continue;
            var label=mapLabels[ship];
            if(!label.ClassListContains("hidden") && label.worldBound.Contains(panel))return ship;
            float distance;
            if(World.ViewMode=="Chart")
            {
                var center=World.ViewCamera.WorldToScreenPoint(World.DisplayPosition(ship));
                distance=((Vector2)center-screen).sqrMagnitude;
                if(distance>radius*radius && !World.MarkerHit(ship,screen,center))continue;
            }
            else if(World.ViewMode=="3D" && wreckPins.TryGetValue(ship,out var pin) && !pin.ClassListContains("hidden"))
            {
                distance=(pin.worldBound.center-panel).sqrMagnitude;
                if(!pin.worldBound.Contains(panel) && (!touch || distance>TouchPickRadiusPanelUnits*TouchPickRadiusPanelUnits))continue;
            }
            else continue;
            if(distance<best){nearest=ship;best=distance;}
        }
        return nearest;
    }

    void UpdateWreckHover(Rect area)
    {
        var ship=!modal && mapHover.HasValue?PickWreck(mapHover.Value,false):null;
        if(ship!=null && (!Session.CanInspect(ship) || World.Pick(PanelToScreen(mapHover.Value))!=null))ship=null;
        if(hoveredWreck!=ship)
        {
            if(hoveredWreck!=null)
            {
                mapLabels[hoveredWreck].RemoveFromClassList("wreck-hover");
                if(wreckPins.TryGetValue(hoveredWreck,out var oldPin))oldPin.RemoveFromClassList("wreck-hover");
            }
            hoveredWreck=ship;
            if(wreckHint!=null)wreckHint.style.display=DisplayStyle.None;
        }
        if(ship==null)return;
        mapLabels[ship].AddToClassList("wreck-hover");
        if(wreckPins.TryGetValue(ship,out var pin))pin.AddToClassList("wreck-hover");
        if(wreckHint==null)
        {
            wreckHint=new Label{pickingMode=PickingMode.Ignore};
            wreckHint.AddToClassList("battle-icon-tooltip");
            mapInput.Add(wreckHint);
        }
        var time=ship.loss!=null && ship.loss.time!=default?$"  {Session.ToScenarioTime(ship.loss.time):HH:mm:ss}":"";
        wreckHint.text=mapLabels[ship].text+time+"\n"+U("Ui.Ship State");
        wreckHint.style.display=DisplayStyle.Flex;
        var local=mapInput.WorldToLocal(mapHover.Value);
        var size=wreckHint.MeasureTextSize(wreckHint.text,0,VisualElement.MeasureMode.Undefined,0,VisualElement.MeasureMode.Undefined);
        wreckHint.style.left=Mathf.Clamp(local.x+12,area.xMin,Mathf.Max(area.xMin,area.xMax-size.x-20));
        wreckHint.style.top=local.y-size.y-25<area.yMin?local.y+16:local.y-size.y-25;
    }
}
}
