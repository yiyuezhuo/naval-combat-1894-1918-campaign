using NavalCombat.Avalonia.Controls;
using UnityEngine;

namespace NavalCombat.Unity;

// All positions and clearances here are in metres relative to the rendered ship.
internal sealed class NavalWalkDeck
{
    const float Radius = .27f;
    readonly Vector2[] rim;
    readonly Vector2[] hullLimit;
    readonly ShipGraphicPart floor;
    readonly float minX,maxX,minY,maxY;
    readonly ShipGraphicPart[] obstacles;
    readonly float beam, length;
    internal readonly float Height;

    internal NavalWalkDeck(ShipLayoutMesh.Model model, float length, float beam, bool mainBridge)
    {
        this.length = length;
        this.beam = beam;
        var layout = model.Layout;
        var hull = layout.Hull.Select(p => new Vector2((float)layout.HullXAtDepth(p.X,p.Y,0)*beam, (float)p.Y*length)).ToArray();
        if (mainBridge)
        {
            var bridge=layout.Parts.FirstOrDefault(p=>!string.IsNullOrEmpty(layout.MainBridgeId) &&
                p.StructureId==layout.MainBridgeId && ShipGraphicLayoutBuilder.CanBeBridge(p.Kind));
            if (bridge==null) throw new InvalidOperationException(NavalText.Instance.Text("Ui.Deck.NoBridge"));
            // A wheelhouse mounted on a bridge deck has walkable wings around its cabin.
            floor=bridge.Kind==ShipGraphicPartKind.Deckhouse
                ? layout.Parts.FirstOrDefault(p=>p.Kind==ShipGraphicPartKind.Deck && p.StructureId==bridge.SourceStructure?.parentId
                    && Math.Abs(p.Z+p.Height-bridge.Z)<.05) ?? bridge : bridge;
        }
        Height=floor==null ? (float)layout.Freeboard : (float)(floor.Z+floor.Height);
        rim=hull;
        if (floor!=null)
        {
            var width=floor.Kind==ShipGraphicPartKind.Bridge && floor.HalfOutline==null ? floor.WingWidth : floor.Width;
            IEnumerable<(double X,double Y)> shape=floor.HalfOutline!=null ? floor.Outline() :
                floor.StructureStyle==ShipStructureStyle.BeveledDeckhouse ? ShipGraphicLayoutBuilder.HousingOutline(ShipGunHousingShape.Beveled) :
                new (double,double)[]{(-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5)};
            rim=shape.Select(v=>new Vector2((float)(floor.X+v.X*width)*beam,(float)(floor.Y+v.Y*floor.Length)*length)).ToArray();
            if (floor.Kind==ShipGraphicPartKind.Deck && floor.HalfOutline==null) hullLimit=hull;
        }
        minX=rim.Min(p=>p.x); maxX=rim.Max(p=>p.x);
        minY=rim.Min(p=>p.y); maxY=rim.Max(p=>p.y);
        obstacles = layout.Parts.Where(p => p.Kind is ShipGraphicPartKind.Gun or ShipGraphicPartKind.DeckTorpedo
            or ShipGraphicPartKind.Deck or ShipGraphicPartKind.Deckhouse or ShipGraphicPartKind.Bridge
            or ShipGraphicPartKind.Funnel or ShipGraphicPartKind.Mast).ToArray();
    }

    bool Blocked(Vector2 point, float bottom, float top, float margin)
    {
        foreach (var p in obstacles)
        {
            float z = (float)p.Z;
            // Elevated guns have a pedestal down to the supporting deck.
            float baseHeight = floor==null && p.Kind == ShipGraphicPartKind.Gun ? Height : z;
            if (z+p.Height <= bottom || baseHeight >= top) continue;
            if (p.Overlaps(point.x/beam, point.y/length, margin/beam, margin/length)) return true;
        }
        if (floor?.Fittings!=null)
            foreach (var fitting in floor.Fittings)
            {
                float z=Height+(float)fitting.z;
                if (z+fitting.height<=bottom || z>=top) continue;
                var offset=point-new Vector2((float)(floor.X*beam+fitting.x),(float)(floor.Y*length+fitting.y));
                float angle=(float)fitting.heading*Mathf.Deg2Rad;
                float c=Mathf.Cos(angle), s=Mathf.Sin(angle);
                if (Mathf.Abs(offset.x*c-offset.y*s)<fitting.width*.5+margin &&
                    Mathf.Abs(offset.x*s+offset.y*c)<fitting.length*.5+margin) return true;
            }
        return false;
    }

    static bool Inside(Vector2[] rim, Vector2 point)
    {
        bool inside = false;
        for (int i=0, j=rim.Length-1; i<rim.Length; j=i++)
        {
            var a=rim[j]; var b=rim[i];
            var edge=b-a;
            float t=edge.sqrMagnitude>0 ? Mathf.Clamp01(Vector2.Dot(point-a,edge)/edge.sqrMagnitude) : 0;
            if ((point-a-edge*t).sqrMagnitude < Radius*Radius) return false;
            if ((a.y>point.y)!=(b.y>point.y) && point.x<a.x+(point.y-a.y)*edge.x/edge.y) inside=!inside;
        }
        return inside;
    }

    internal bool CanStand(Vector2 point) => Inside(rim,point) && (hullLimit==null || Inside(hullLimit,point))
        && !Blocked(point, Height+.05f, Height+1.8f, Radius);

    internal bool TrySpawn(Vector2 bridge, out Vector2 spawn)
    {
        spawn=bridge;
        if (CanStand(spawn)) return true;
        float best=float.PositiveInfinity;
        // Nearest clear spot to the bridge, including narrow side passages.
        for (float y=minY+Radius; y<=maxY-Radius; y+=.3f)
        {
            float dy=y-bridge.y;
            if (dy*dy>=best) continue;
            for (float x=minX+Radius; x<=maxX-Radius; x+=.3f)
            {
                var candidate=new Vector2(x,y);
                float distance=(candidate-bridge).sqrMagnitude;
                if (distance>=best || !CanStand(candidate)) continue;
                spawn=candidate;
                best=distance;
            }
        }
        return float.IsFinite(best);
    }

    internal Vector2 Move(Vector2 from, Vector2 delta, Action<Vector2> record=null)
    {
        int steps=Mathf.Max(1,Mathf.CeilToInt(delta.magnitude/.12f));
        var step=delta/steps;
        for (int i=0;i<steps;i++)
        {
            if (CanStand(from+step)) { from+=step; record?.Invoke(from); }
            else
            {
                var along=new Vector2(0,step.y);
                var across=new Vector2(step.x,0);
                if (along!=Vector2.zero && CanStand(from+along)) { from+=along; record?.Invoke(from); }
                if (across!=Vector2.zero && CanStand(from+across)) { from+=across; record?.Invoke(from); }
            }
        }
        return from;
    }

    internal float CameraDistance(Vector3 pivot, Vector3 direction, float desired)
    {
        const float step=.12f;
        for (float distance=step; distance<=desired+step; distance+=step)
        {
            var p=pivot+direction*Mathf.Min(distance,desired);
            if (p.y<Height+.16f || Blocked(new Vector2(p.x,p.z),p.y-.16f,p.y+.16f,.16f))
                return Mathf.Max(.12f,distance-step);
        }
        return desired;
    }
}
