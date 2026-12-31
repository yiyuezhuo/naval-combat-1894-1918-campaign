using NavalCombat.Avalonia.Controls;
using NavalCombatCore;
using UnityEngine;

namespace NavalCombat.Unity
{
public sealed partial class NavalWorld
{
    // Stable identity/ownership; the container stays at the world origin so historical
    // wake samples do not move with the vessel. Only Model follows the vessel pose.
    sealed class ShipView
    {
        public Transform Root,Model,Weapons;
        public ShipLayoutMesh.Model Geometry;
        public MeshFilter Hull,Marker;
        public MeshRenderer BowWave,FunnelSmoke;
        public FunnelTrail SmokeTrail;
        public float BowSpeed=-1;
        public MaterialPropertyBlock DeckShadows;
        public bool Ruined;
        public float SinkProgress;
        public Transform[] Mounts;
        public Transform[] Lamps;
        public bool LightsWereOn;
        public DateTime LightStep;
        public HashSet<ShipLog> LightTargets;
        public Transform[][] Barrels;
        public Transform[] ModelParts;
        public int ModelLayer=-1;
    }
    readonly Dictionary<ShipLog,ShipView> shipViews=new();
    readonly HashSet<ShipLog> visibleShips=new();
    internal bool ShowSunkenShips { get; set; }
    internal static bool IsSunkenShip(ShipLog ship)=>ship.mapState==MapState.Destroyed && !ship.IsLandBattery();
    static Transform Child(string name,Transform parent)
    {
        var t=new GameObject(name).transform;t.SetParent(parent,false);return t;
    }
    ShipView GetShipView(ShipLog ship)
    {
        if(!shipViews.TryGetValue(ship,out var view))
        {
            view=new ShipView{Root=Child($"{ship.GetMemberName()} [{ship.objectId}]",shipRenderRoot)};
            shipViews.Add(ship,view);
        }
        return view;
    }
    MeshFilter ShipPart(string name,Transform parent,float[] geometry)
    {
        var t=Child(name,parent);var filter=t.gameObject.AddComponent<MeshFilter>();
        filter.sharedMesh=GetMesh(geometry);t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=shipMaterial;return filter;
    }
    void BuildShipView(ShipView view,ShipLayoutMesh.Model model,bool landBattery)
    {
        if(view.Model!=null){view.Model.gameObject.SetActive(false);Destroy(view.Model.gameObject);}
        view.Geometry=model;view.Model=Child("Model",view.Root);
        view.Hull=ShipPart("Hull and superstructure",view.Model,model.StaticGeometry);
        view.DeckShadows=DeckShadows(model);
        view.Hull.GetComponent<MeshRenderer>().SetPropertyBlock(view.DeckShadows);
        view.Lamps=new Transform[model.Searchlights.Count];
        for(int i=0;i<view.Lamps.Length;i++)
        {
            var lamp=model.Searchlights[i];
            var pivot=view.Lamps[i]=ShipPart("Searchlight",view.Model,model.SearchlightGeometry).transform;
            pivot.localPosition=new Vector3(lamp.Base.X,lamp.Base.Z,lamp.Base.Y);
            pivot.localScale=new Vector3(lamp.Scale.X,lamp.Scale.Z,lamp.Scale.Y);
            pivot.localRotation=Quaternion.Euler(0,lamp.Heading,0);
        }
        view.Ruined=false;
        view.BowWave=null;
        view.FunnelSmoke=null;
        if(!landBattery)
        {
            BuildBowWave(view);
            BuildFunnelSmoke(view);
        }
        view.Weapons=Child("Weapons",view.Model);
        view.Mounts=new Transform[model.weapons.Count];view.Barrels=new Transform[model.weapons.Count][];
        for(int i=0;i<model.weapons.Count;i++)
        {
            var weapon=model.weapons[i];var pieces=model.WeaponGeometry[i];
            var mount=view.Mounts[i]=Child($"{weapon.Part.Kind} {i+1} [{weapon.Part.MountRecordId}]",view.Weapons);
            mount.localPosition=new Vector3(weapon.Origin.X,weapon.Origin.Z,weapon.Origin.Y);
            if(pieces.Housing.Length>0)ShipPart("Housing",mount,pieces.Housing);
            view.Barrels[i]=new Transform[pieces.Barrels.Length];
            for(int j=0;j<pieces.Barrels.Length;j++)view.Barrels[i][j]=ShipPart($"Barrel {j+1}",mount,pieces.Barrels[j]).transform;
        }
        view.ModelParts=view.Model.GetComponentsInChildren<Transform>(true);view.ModelLayer=-1;
    }
    internal static MaterialPropertyBlock DeckShadows(ShipLayoutMesh.Model model)
    {
        // Match the shader array bounds. Prioritize major silhouettes on busy ships.
        const int limit=24, stripLimit=128;
        var bases=new Vector4[limit];var extents=new Vector4[limit];
        Vector4[] strips=null;
        int count=0, stripCount=0;
        foreach(var v in model.ShadeVolumes.OrderByDescending(v=>v.Size.X*v.Size.Y*v.Size.Z))
        {
            if(count==limit)break;
            int first=stripCount;
            if(v.Outline!=null)
            {
                strips??=new Vector4[stripLimit];
                for(int j=1;j<v.Outline.Length;j++)
                {
                    var a=v.Outline[j-1];var b=v.Outline[j];
                    if(a.y==b.y)continue; // Step between two strips, as in the roof mesh.
                    // Never substitute a box or a partial footprint for an over-budget outline.
                    if(stripCount==stripLimit){stripCount=first;break;}
                    strips[stripCount++]=new Vector4((float)a.x*v.Size.X,(float)a.y*v.Size.Y,
                                                      (float)b.x*v.Size.X,(float)b.y*v.Size.Y);
                }
                if(stripCount==first)continue;
            }
            bases[count]=new Vector4(v.Base.X,v.Base.Y,v.Base.Z,v.Base.Z+v.Size.Z);
            // z: 0 box, 1 ellipse, negative strip count for a symmetric outline.
            extents[count++]=new Vector4(Mathf.Max(.1f,v.Size.X*.5f),Mathf.Max(.1f,v.Size.Y*.5f),
                                          v.Round?1:first-stripCount,first);
        }
        var block=new MaterialPropertyBlock();
        block.SetVectorArray("_ShadeBase",bases);block.SetVectorArray("_ShadeExtent",extents);
        if(stripCount>0)block.SetVectorArray("_ShadeStrips",strips);
        block.SetFloat("_ShadeCount",count);
        block.SetFloat("_Freeboard",(float)model.Layout.Freeboard);
        return block;
    }
    void UpdateShipViews()
    {
        beamCount=0;
        visibleShips.Clear();
        foreach(var ship in Session.GameState.shipLogsOnMapOrDestroyed)
        {
            if(!Session.CanDisplay(ship))continue;
            // The final plunge continues in model views even with wreck markers hidden.
            var sinking=SinkingMotion.At(ship,displayTime,Session.GameState.scenarioState.dateTime);
            if(sinking.Submerged && (!ShowSunkenShips || ViewMode!="Chart"))continue;
            visibleShips.Add(ship);var view=GetShipView(ship);view.Root.gameObject.SetActive(true);
            var position=DisplayPosition(ship);
            view.SinkProgress=sinking.Progress;
            bool marker=RenderChartMarker(ship,position,sinking.Submerged);
            if(view.Marker!=null)view.Marker.gameObject.SetActive(marker && (ShowSunkenShips || !IsSunkenShip(ship)));
            bool closeUp=NearPreview(position);
            if(sinking.Submerged || (marker&&!closeUp))
            {
                // Keep the trail while the chart substitutes a symbol for the model.
                if(!sinking.Submerged && !ship.IsLandBattery() && ship.operationalState==ShipOperationalState.Operational)
                    SampleFunnelTrail(view,ship);
                if(view.Model!=null)view.Model.gameObject.SetActive(false);
                continue;
            }
            var pose=ShipLayoutMesh.UpdatePose(ship,paintYear);pose.ApplyShots(ship,Gunfire,DisplayHeading(ship));
            if(!ReferenceEquals(view.Geometry,pose.Model))BuildShipView(view,pose.Model,ship.IsLandBattery());
            int layer=marker?PreviewLayer:0;
            if(view.ModelLayer!=layer){foreach(var part in view.ModelParts)part.gameObject.layer=layer;view.ModelLayer=layer;}
            view.Model.gameObject.SetActive(true);
            float scale=ShipScale(ship);
            var orientation=Quaternion.Euler(0,DisplayHeading(ship),0);
            if(sinking.Active)
            {
                var (tilt,drop)=sinking.Pose(view.Hull.sharedMesh.bounds,(float)view.Geometry.Layout.Freeboard);
                orientation*=tilt;
                position.y-=drop*scale;
            }
            view.Model.SetPositionAndRotation(position,orientation);
            view.Model.localScale=Vector3.one*scale;
            // Land emplacements keep their existing destroyed geometry. Ships
            // take their fittings, weapons and shadows down with the hull.
            bool ruined=ship.mapState==MapState.Destroyed && ship.IsLandBattery();
            UpdateSearchlights(view,ship,ruined);
            float speed=(float)ship.speedKnots;
            if(motionFraction<1 && previousShips.TryGetValue(ship,out var before))
                speed=Mathf.Lerp(before.speed,speed,motionFraction);
            bool disabled=!ship.IsOnMap() || ship.operationalState==ShipOperationalState.FloodingObstruction;
            UpdateBowWave(view,ship,disabled,speed);
            UpdateFunnelSmoke(view,ship,disabled,speed);
            if(view.Ruined!=ruined)
            {
                view.Hull.GetComponent<MeshRenderer>().SetPropertyBlock(ruined?null:view.DeckShadows);
                view.Hull.sharedMesh=GetMesh(ruined?pose.Model.DestroyedGeometry:pose.Model.StaticGeometry);
                view.Ruined=ruined;
            }
            view.Weapons.gameObject.SetActive(!ruined&&(distance<=35000||closeUp));
            if(ruined||(distance>35000&&!closeUp))continue;
            for(int i=0;i<view.Mounts.Length;i++)
            {
                view.Mounts[i].localRotation=Quaternion.Euler(0,(float)pose.Angles[i],0);
                for(int j=0;j<view.Barrels[i].Length;j++)view.Barrels[i][j].localPosition=new Vector3(0,0,-pose.Recoils[i][j]);
            }
        }
        foreach(var pair in shipViews)if(!visibleShips.Contains(pair.Key))pair.Value.Root.gameObject.SetActive(false);
        FinishSearchlights();
    }
    void ResetShipViews()
    {
        ResetSearchlights();
        foreach(var view in shipViews.Values){view.Root.gameObject.SetActive(false);Destroy(view.Root.gameObject);}
        shipViews.Clear();visibleShips.Clear();
        foreach(var mesh in bowMeshes.Values)Destroy(mesh);
        bowMeshes.Clear();
        Destroy(bowMaterial);bowMaterial=null;
        foreach(var mesh in funnelMeshes.Values)Destroy(mesh);
        funnelMeshes.Clear();
        Destroy(funnelMaterial);funnelMaterial=null;
    }
}
}
