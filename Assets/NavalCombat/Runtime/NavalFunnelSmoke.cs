using NavalCombat.Avalonia.Controls;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.Rendering;

namespace NavalCombat.Unity;

public sealed partial class NavalWorld
{
    const int TailLifetime=48;
    const int SamplesPerFunnel=40;
    static readonly int FunnelTrackId=Shader.PropertyToID("_FunnelTrack");
    static readonly int SmokePhaseId=Shader.PropertyToID("_SmokePhase");
    static readonly int SteamDemandId=Shader.PropertyToID("_SteamDemand");
    readonly Dictionary<ShipLayoutMesh.Model,Mesh> funnelMeshes=new();
    Material funnelMaterial;
    MaterialPropertyBlock funnelProperties;

    // One pose per simulation second, shared by all outlets. Include the step
    // ahead of the interpolated display time and both ends of the oldest interval.
    sealed class FunnelTrail
    {
        public readonly Vector4[] Poses=new Vector4[TailLifetime+2];
        public DateTime Time,ContactSince;
        public float Speed,Heading,Scale,Demand;
        public int SeaState;
        public bool Dirty;
    }

    void SetFunnelTime()
    {
        // Use the capped wave clock for turbulence. The trail still follows simulation time.
        SetWaveParameters(funnelMaterial);
        funnelMaterial.SetFloat("_StepLag",1-motionFraction);
    }

    void SampleFunnelTrail(ShipView view,ShipLog ship)
    {
        var trail=view.SmokeTrail??=new FunnelTrail();
        var now=Session.GameState.scenarioState.dateTime;
        if(trail.Time==now && trail.Time!=default)return;
        var since=Session.IsContact(ship)?Session.VisibleSince(ship):default;
        var p=Project(ship.position.LatDeg,ship.position.LonDeg);
        float heading=(float)ship.headingDeg,speed=(float)ship.speedKnots*.514444f;
        var pose=FunnelPose(p,heading);
        var poses=trail.Poses;
        double elapsed=(now-trail.Time).TotalSeconds;
        // BattleSession advances at most 60 seconds per frame.
        bool reset=trail.Time==default || trail.ContactSince!=since || elapsed<0 || elapsed>60;
        if(reset)
        {
            // Start with a straight plume. Never carry a hidden course across contact loss.
            // A newly spotted ship has no interpolation interval until its next step.
            int hold=motionFraction<1 && !previousShips.ContainsKey(ship)?1:0;
            for(int i=1;i<poses.Length;i++)
            {
                if(Session.TryReplayMotion(ship,i,out var sample))
                    poses[i]=FunnelPose(Project(sample.Lat,sample.Lon),sample.Heading);
                else if(Session.IsReplay && i>1)
                    poses[i]=poses[i-1];
                else
                    poses[i]=new(p.x-(i-hold)*speed*pose.z,p.z-(i-hold)*speed*pose.w,pose.z,pose.w);
            }
        }
        else if(elapsed>=1)
        {
            int steps=(int)elapsed;
            var old=poses[0];
            if(steps<poses.Length)Array.Copy(poses,0,poses,steps,poses.Length-steps);
            // Multiple steps can pass in one fast-forward frame. Hermite interpolation
            // preserves both end velocities instead of cutting across the turn.
            for(int i=1;i<Math.Min(steps,poses.Length);i++)
            {
                float u=i/(float)steps,v=1-u;
                float a=Mathf.LerpAngle(heading,trail.Heading,u)*Mathf.Deg2Rad;
                float back=i*v*v*speed,forward=steps*u*u*v*trail.Speed;
                float blend=u*u*(3-2*u);
                poses[i]=new(Mathf.Lerp(pose.x,old.x,blend)-back*pose.z+forward*old.z,
                             Mathf.Lerp(pose.y,old.y,blend)-back*pose.w+forward*old.w,
                             Mathf.Sin(a),Mathf.Cos(a));
            }
        }
        // Match the two actual positions used to display the ship, even if
        // a fast-forward frame crossed the start or end of a turn.
        if((reset || elapsed>1) && motionFraction<1 && previousShips.TryGetValue(ship,out var before))
            poses[1]=FunnelPose(before.position,before.heading);
        poses[0]=pose;
        // Replay supplies fractional poses. Advance the history clock only on
        // whole seconds, or a high frame rate would leave the plume behind.
        trail.Time=Session.IsReplay ? now.AddTicks(-(now.Ticks%TimeSpan.TicksPerSecond)) : now;
        trail.ContactSince=since;
        trail.Heading=heading;
        trail.Speed=speed;
        trail.Dirty=true;
    }

    static Vector4 FunnelPose(Vector3 position,float heading)
        =>new(position.x,position.z,Mathf.Sin(heading*Mathf.Deg2Rad),Mathf.Cos(heading*Mathf.Deg2Rad));

    void BuildFunnelSmoke(ShipView view)
    {
        var model=view.Geometry;
        if(model.FunnelOutlets.Count==0)return;
        if(!funnelMaterial)
        {
            funnelMaterial=new Material(Resources.Load<Shader>("Naval/FunnelSmoke"));
            funnelMaterial.SetTexture("_FunnelNoise",Resources.Load<Texture2D>("Naval/FunnelNoise"));
            funnelMaterial.SetFloat("_TailLifetime",TailLifetime);
            funnelMaterial.SetFloat("_SampleSeconds",(float)TailLifetime/SamplesPerFunnel);
            SetFunnelTime();
            funnelProperties=new MaterialPropertyBlock();
        }
        if(!funnelMeshes.TryGetValue(model,out var mesh))
            funnelMeshes.Add(model,mesh=CreateFunnelMesh(model));
        var go=Child("Funnel smoke",view.Model).gameObject;
        go.AddComponent<MeshFilter>().sharedMesh=mesh;
        view.FunnelSmoke=go.AddComponent<MeshRenderer>();
        view.FunnelSmoke.sharedMaterial=funnelMaterial;
        view.FunnelSmoke.shadowCastingMode=ShadowCastingMode.Off;
        view.FunnelSmoke.receiveShadows=false;
        if(view.SmokeTrail!=null)view.SmokeTrail.Dirty=true;
    }

    void UpdateFunnelSmoke(ShipView view,ShipLog ship,bool destroyed,float speed)
    {
        if(!view.FunnelSmoke)return;
        view.FunnelSmoke.enabled=!destroyed && ship.operationalState==ShipOperationalState.Operational;
        if(!view.FunnelSmoke.enabled){view.SmokeTrail=null;return;}
        SampleFunnelTrail(view,ship);
        var trail=view.SmokeTrail;
        float scale=ShipScale(ship);
        int seaState=Mathf.Clamp(Session.GameState.scenarioState.seaStateBeaufort,0,12);
        // Only fresh exhaust responds to additional steam demand. Use the order
        // received by the boiler room, which can lag behind the bridge.
        float demand=Mathf.Clamp01((Mathf.Abs((float)ship.desiredSpeedKnotsForBoilerRoom)-Mathf.Abs(speed))*.25f);
        bool refreshBounds=trail.Dirty || scale!=trail.Scale || seaState!=trail.SeaState;
        if(!refreshBounds && demand==trail.Demand)return;
        trail.Demand=demand;
        funnelProperties.SetVectorArray(FunnelTrackId,trail.Poses);
        funnelProperties.SetFloat(SteamDemandId,demand);
        funnelProperties.SetFloat(SmokePhaseId,(ship.GetHashCode() & 1023)/1024f);
        view.FunnelSmoke.SetPropertyBlock(funnelProperties);
        if(!refreshBounds)return;
        trail.Dirty=false;
        trail.Scale=scale;
        trail.SeaState=seaState;

        UpdateFunnelBounds(view,trail);
    }

    void UpdateFunnelBounds(ShipView view,FunnelTrail trail)
    {
        // A local aft-facing box would cull the old part of a curved plume.
        float scale=trail.Scale;
        var outlets=funnelMeshes[view.Geometry].bounds;
        var head=trail.Poses[0];
        float minX=head.x,maxX=head.x,minZ=head.y,maxZ=head.y;
        foreach(var pose in trail.Poses)
        {
            if(pose.x<minX)minX=pose.x;
            if(pose.x>maxX)maxX=pose.x;
            if(pose.y<minZ)minZ=pose.y;
            if(pose.y>maxZ)maxZ=pose.y;
        }
        float spread=(outlets.center.magnitude+outlets.extents.magnitude+80)*scale+trail.SeaState*.65f*TailLifetime;
        view.FunnelSmoke.bounds=new Bounds(
            new Vector3((minX+maxX)*.5f,(outlets.center.y+30)*scale,(minZ+maxZ)*.5f),
            new Vector3(maxX-minX+2*spread,(outlets.size.y+200)*scale,maxZ-minZ+2*spread));
    }

    // One draw for all funnels on a ship. The shader expands and advects each puff
    // from its outlet, so pausing and fast-forwarding require no particle catch-up.
    static Mesh CreateFunnelMesh(ShipLayoutMesh.Model model)
    {
        Vector2[] corners={new(-1,-1),new(1,-1),new(1,1),new(-1,1)};
        var vertices=new List<Vector3>();
        var data=new List<Vector4>();
        var indices=new List<int>();
        foreach(var (center,radius) in model.FunnelOutlets)
        {
            var outlet=new Vector3(center.X,center.Z,center.Y);
            float outletRadius=Mathf.Clamp(radius,.18f,4);
            for(int i=SamplesPerFunnel-1;i>=0;i--)
            {
                float u=(i+.5f)/SamplesPerFunnel;
                int start=vertices.Count;
                foreach(var corner in corners)
                {
                    vertices.Add(outlet);
                    data.Add(new Vector4(corner.x,corner.y,u,outletRadius));
                }
                indices.Add(start);indices.Add(start+1);indices.Add(start+2);
                indices.Add(start);indices.Add(start+2);indices.Add(start+3);
            }
        }
        var mesh=new Mesh{name="Funnel smoke billboards"};
        if(vertices.Count>65535)mesh.indexFormat=IndexFormat.UInt32;
        mesh.SetVertices(vertices);mesh.SetUVs(0,data);mesh.SetTriangles(indices,0);
        mesh.UploadMeshData(true);
        return mesh;
    }
}
