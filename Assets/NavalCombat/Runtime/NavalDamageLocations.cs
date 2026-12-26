using NavalCombat.Avalonia.Controls;
using NavalCombatCore;
using UnityEngine;

namespace NavalCombat.Unity
{
public sealed partial class NavalWorld
{
    // Locations in the rules are regions, not individual mesh triangles. Pick
    // once in unscaled ship coordinates, sharing the anchor with the projectile.
    Vector3 DamagePoint(ShipLog ship,Vector3 local)
    {
        if(shipViews.TryGetValue(ship,out var view) && view.SinkProgress>0 && view.Model && view.Model.gameObject.activeInHierarchy)
            return view.Model.TransformPoint(local);
        return DisplayPosition(ship)+Quaternion.Euler(0,DisplayHeading(ship),0)*local*ShipScale(ship);
    }

    readonly struct DamageHull
    {
        readonly ShipClassGraphicLayout layout;
        public readonly float Length,Beam;
        public float DeckHeight=>(float)(layout?.Freeboard??4);
        public DamageHull(ShipLog ship)
        {
            (Length,Beam)=NavalShipMesh.Dimensions(ship.shipClass);
            layout=ShipLayoutMesh.CanGenerate(ship.shipClass)?ShipLayoutMesh.Cached(ship.shipClass).Layout:null;
        }

        public Vector3 Side(float station,float height,float side,bool broadside=true)
        {
            int sign=side<0?-1:1;
            var (x,z)=layout?.HullPortPosition(broadside,sign,station,height)??
                (broadside?(sign*.48,station):(station,sign*.48));
            return new Vector3((float)x*Beam,height,(float)z*Length);
        }

        public Vector3 Deck(float station,float across)
        {
            station=Mathf.Clamp(station,-.44f,.44f);
            float height=DeckHeight;
            float x=Side(station,height,across).x*Mathf.Clamp01(Mathf.Abs(across));
            if(layout!=null)
                foreach(var p in layout.Parts)
                    if(p.Kind is ShipGraphicPartKind.Deck or ShipGraphicPartKind.Bridge or ShipGraphicPartKind.Deckhouse or ShipGraphicPartKind.Gun
                       && p.Overlaps(x/Beam,station))
                        height=Mathf.Max(height,(float)(p.Z+p.Height));
            return new Vector3(x,height+.15f,station*Length);
        }

        public Vector3 Structure(ArmorLocation? area,float side,System.Random random)
        {
            bool gun=area is ArmorLocation.TurretVertical or ArmorLocation.TurretHorizontal or ArmorLocation.Barbette;
            ShipGraphicPart selected=null;
            int rank=0,count=0;
            if(layout!=null)
                foreach(var p in layout.Parts)
                {
                    if(gun?p.Kind!=ShipGraphicPartKind.Gun:p.Kind is not (ShipGraphicPartKind.Bridge or ShipGraphicPartKind.Deckhouse))continue;
                    int priority=gun?(p.Appearance==ShipGunAppearance.Turret?2:1):
                        (area==ArmorLocation.ConningTower&&p.Kind==ShipGraphicPartKind.Bridge?2:1);
                    if(priority<rank)continue;
                    if(priority>rank){count=0;rank=priority;}
                    if(random.Next(++count)==0)selected=p;
                }
            if(selected==null)return Deck(gun?.28f:.1f,0);
            bool top=area is ArmorLocation.TurretHorizontal or ArmorLocation.SuperStructureHorizontal;
            double height=selected.Z+selected.Height*(top?1:area==ArmorLocation.Barbette?0:.65);
            return new Vector3((float)(selected.X+(top?0:side*.45*selected.Width))*Beam,
                (float)height,(float)selected.Y*Length);
        }
    }

    Vector3 ImpactLocal(GunneryShotResolvedEvent shot,ShipLog ship,Vector3 source)
    {
        var hull=new DamageHull(ship);
        float side=Mathf.Sign((Quaternion.Euler(0,-DisplayHeading(ship),0)*(source-DisplayPosition(ship))).x);
        if(shot.MerchantLocation is {} location)
        {
            if(location==HitLocationMerchantVessel.Superstructure)return hull.Structure(null,side,effectRandom);
            if(location==HitLocationMerchantVessel.Propulsion)return hull.Side(-.12f,1,side);
            float area=.33f-((int)location-(int)HitLocationMerchantVessel.CargoArea1)*.22f;
            return hull.Deck(area+RandomEffect(-.05f,.05f),side*.56f);
        }
        return shot.Armor switch
        {
            ArmorLocation.Deck=>hull.Deck(RandomEffect(-.41f,.41f),RandomEffect(-.8f,.8f)),
            ArmorLocation.MainBelt=>hull.Side(RandomEffect(-.23f,.23f),hull.DeckHeight*.4f,side),
            ArmorLocation.BeltEnd=>hull.Side(RandomEffect(.28f,.43f)*(effectRandom.Next(2)*2-1),hull.DeckHeight*.45f,side),
            null or ArmorLocation.Ineffective=>hull.Side(RandomEffect(-.4f,.4f),hull.DeckHeight*.8f,side),
            _=>hull.Structure(shot.Armor,side,effectRandom)
        };
    }

    Vector3 TorpedoLocal(ShipBlastEvent blast,ShipLog ship)
    {
        var hull=new DamageHull(ship);
        var source=Quaternion.Euler(0,-DisplayHeading(ship),0)*
            (Project(blast.LatitudeDeg,blast.LongitudeDeg)-DisplayPosition(ship));
        var incoming=Quaternion.Euler(0,(float)blast.TorpedoHeadingDeg.Value-DisplayHeading(ship),0)*Vector3.back;
        if(Mathf.Abs(incoming.z)>.97f)
            return hull.Side(Mathf.Clamp(source.x/hull.Beam,-.25f,.25f),.35f,incoming.z,false);
        // Project the last pre-collision position along the torpedo track.
        float station=(source.z+(.47f*hull.Beam*Mathf.Sign(incoming.x)-source.x)*incoming.z/incoming.x)/hull.Length;
        return hull.Side(Mathf.Clamp(station,-.44f,.44f),.35f,incoming.x);
    }
}
}
