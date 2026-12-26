using NavalCombatCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NavalCombat.Unity
{
public sealed partial class NavalWorld
{
    sealed class FireSite
    {
        public ShipLog Owner;
        public Vector3 Local;
        public float Phase,Severity,Fade=1,Smoke=1;
        public bool Burning;
    }
    readonly Dictionary<SubState,FireSite> fireSites=new();
    readonly List<SubState> deadFires=new();
    readonly List<Vector3> flameVertices=new();
    readonly List<Vector4> flameUvs=new();
    readonly List<int> flameIndices=new();
    Mesh flameMesh;
    Material flameMaterial;
    float fireTime;

    FireSite LocateFire(ShipLog ship,SubState state)
    {
        // Stable fallback for a scenario/save without a projectile in flight.
        uint seed=17;
        foreach(char c in state.objectId??ship.objectId)seed=unchecked(seed*31+c);
        float section=(seed%1001)*.001f-.5f;
        float across=((seed>>12)%1001)*.001f-.5f;
        var hull=new DamageHull(ship);
        float station=section*.7f;
        if(state is SectorFireState sector)
        {
            station=section*.18f+(sector.fireAndSmokeVLocation switch
            {
                SectorFireState.SectionVLocation.Front=>.29f,
                SectorFireState.SectionVLocation.After=>-.29f,
                _=>0
            });
        }
        else if(state.objectId!=null&&ignitionPoints.TryGetValue(state.objectId,out var hit))
        {
            station=hit.z/hull.Length;
            across=Mathf.Clamp(hit.x/hull.Beam*2,-.83f,.83f);
        }
        return new FireSite{Owner=ship,Local=hull.Deck(station,across),Phase=seed%997*.01f};
    }

    void UpdateShipFires(float dt)
    {
        foreach(var fire in fireSites.Values)fire.Burning=false;
        foreach(var ship in visibleShips)
        {
            if(ship.mapState!=MapState.Deployed)continue;
            foreach(var state in ship.subStates)
            {
                if(state.severity<=0||pendingFires.Contains(state.objectId))continue;
                if(state.lifeCycle!=StateLifeCycle.ShipboardFire&&state is not (SectorFireState or ShipboardFireState))continue;
                if(!fireSites.TryGetValue(state,out var site))
                {
                    EnsureGunneryEffects();
                    fireSites.Add(state,site=LocateFire(ship,state));
                }
                site.Severity=(float)state.severity;
                site.Burning=true;
                site.Fade=1;
            }
        }
        if(fireSites.Count==0)return;
        flameVertices.Clear();flameIndices.Clear();flameUvs.Clear();
        deadFires.Clear();
        int smokeBudget=160;
        foreach(var pair in fireSites)
        {
            var site=pair.Value;
            if(!site.Burning)site.Fade-=dt/1.5f;
            if(site.Fade<=0||!visibleShips.Contains(site.Owner)||shipViews[site.Owner].SinkProgress>=1)
            {
                deadFires.Add(pair.Key);
                continue;
            }
            DrawFire(site,dt,ref smokeBudget);
        }
        foreach(var state in deadFires)fireSites.Remove(state);
        UploadFlames();
    }

    void DrawFire(FireSite site,float dt,ref int smokeBudget)
    {
        float severity=site.Severity;
        int tier=severity<20?0:severity<50?1:severity<80?2:severity<100?3:4;
        float scale=ShipScale(site.Owner);
        float height=scale*(tier switch{0=>1.6f,1=>5.5f,2=>10,3=>14,_=>18});
        float phase=fireTime+site.Phase;
        float pulse=1+.11f*Mathf.Sin(phase*9)+.08f*Mathf.Sin(phase*17.8f);
        var root=DamagePoint(site.Owner,site.Local);
        if(root.y<0)return;
        int count=1+2*tier;
        for(int i=0;i<count&&flameVertices.Count<8192;i++)
        {
            float angle=site.Phase+i*2.4f;
            float spread=i==0?0:height*(.18f+.37f*i/count);
            var offset=new Vector3(Mathf.Cos(angle)*spread*.62f,0,Mathf.Sin(angle)*spread);
            float size=height*site.Fade*(i==0?1:.72f+.18f*Mathf.Sin(i+phase*5))*pulse;
            Flame(root+offset,size,site.Phase+i*.31f);
        }
        if(tier>0)
            fireLights.Add((root+Vector3.up*height*.32f,height*3.85f,site.Fade*pulse*(.65f+.51f*tier)));
        if(!site.Burning)return;
        site.Smoke=Mathf.Min(4,site.Smoke+dt*(3+tier*2));
        while(site.Smoke>=1&&smokeBudget>0)
        {
            site.Smoke--;smokeBudget--;
            var start=root+Radial(RandomEffect(0,.3f)*height)+Vector3.up*height*.39f;
            var velocity=SmokeWind+(Radial(RandomEffect(.1f,.82f))+Vector3.up*RandomEffect(2.5f,4.6f)*(1+tier*.26f))*scale;
            float soot=tier==0?.34f:tier==1?.155f:.045f;
            Emit(fireSmoke,start,velocity,(2.8f+height/scale*.57f)*scale*RandomEffect(.8f,1.3f),
                RandomEffect(5,9+tier*1.5f),new Color(soot,soot*.94f,soot*.89f,.47f+tier*.09f));
            if(tier>=2)
                Emit(impactSparks,start,velocity+Vector3.up*RandomEffect(5,10)*scale+Radial(3*scale),
                    scale*RandomEffect(.12f,.3f),RandomEffect(.55f,1.65f),new Color(1,.37f,.05f));
        }
    }

    // All tongues share one dynamic mesh. Orient in the shader so the bridge,
    // the tactical camera and the close-up preview can observe the same fire.
    void Flame(Vector3 anchor,float height,float phase)
    {
        int j=flameVertices.Count;
        for(int i=0;i<4;i++)
        {
            flameVertices.Add(anchor);
            flameUvs.Add(new Vector4(i%2==0?-1:1,i/2,height,phase));
        }
        flameIndices.Add(j);flameIndices.Add(j+1);flameIndices.Add(j+2);
        flameIndices.Add(j+2);flameIndices.Add(j+1);flameIndices.Add(j+3);
    }

    void UploadFlames()
    {
        if(!flameMesh)
        {
            var obj=Child("Shipboard fires",gunneryEffectRoot).gameObject;
            flameMesh=new Mesh{name="Shipboard flame billboards"};
            flameMesh.MarkDynamic();
            obj.AddComponent<MeshFilter>().sharedMesh=flameMesh;
            var renderer=obj.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            flameMaterial=new Material(Resources.Load<Shader>("Naval/ShipFire"));
            flameMaterial.SetTexture("_DensityNoise",Resources.Load<Texture2D>("Naval/FunnelNoise"));
            renderer.sharedMaterial=flameMaterial;
        }
        flameMesh.Clear();
        if(flameVertices.Count==0)return;
        flameMaterial.SetFloat("_FireTime",fireTime);
        flameMesh.SetVertices(flameVertices);flameMesh.SetUVs(0,flameUvs);
        flameMesh.SetTriangles(flameIndices,0);
        var bounds=flameMesh.bounds;
        bounds.Expand(50* Mathf.Max(1,DisplayScale));
        flameMesh.bounds=bounds;
    }

    void ResetBattleDamage()
    {
        queuedBlasts.Clear();explodedShips.Clear();pendingFires.Clear();ignitionPoints.Clear();
        fireSites.Clear();fireLights.Clear();pulses.Clear();fireTime=0;
        if(flameMesh)flameMesh.Clear();
    }
}
}
