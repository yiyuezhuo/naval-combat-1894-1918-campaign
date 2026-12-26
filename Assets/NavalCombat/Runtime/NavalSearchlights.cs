using NavalCombat.Avalonia.Controls;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NavalCombat.Unity;

public sealed partial class NavalWorld
{
    const float LightRange=(float)(NavalUtils.SearchlightSectorRangeYards*.9144);
    // Bound the per-pixel cost of illuminating surfaces, independently of the
    // number of beams visible in a fleet action. Match Searchlights.hlsl.
    const int MaxSurfaceLights=12;
    readonly Vector4[] lampPositions=new Vector4[MaxSurfaceLights];
    readonly Vector4[] lampDirections=new Vector4[MaxSurfaceLights];
    readonly List<Transform> beams=new();
    readonly List<(float distance,int index)> nearbyLights=new();
    int beamCount,previousBeamCount;
    Mesh beamMesh;
    Material beamMaterial;

    static bool LightsOn(ShipLog ship)
    {
        var lights=ship.searchLightHits;
        return ship.IsOnMap() && ship.operationalState!=ShipOperationalState.FloodingObstruction
            && lights!=null && (lights.portEnabled||lights.starboardEnabled)
            && NavalUtils.IsUsingSearchlight(ship);
    }

    // Called only for displayed ships. The tactical sector always remains
    // centred on the model bearing, irrespective of fitting placement.
    void UpdateSearchlights(ShipView view,ShipLog ship,bool ruined)
    {
        bool active=LightsOn(ship);
        var state=ship.searchLightHits;
        bool port=active && state.portEnabled,starboard=active && state.starboardEnabled;
        int left=port?ChooseLamp(view,true,(float)state.portDirectionDeg,-1):-1;
        int right=starboard?ChooseLamp(view,false,(float)state.starboardDirectionDeg,left):-1;
        for(int i=0;i<view.Lamps.Length;i++)
        {
            var pivot=view.Lamps[i];
            if(ruined!=view.Ruined)pivot.gameObject.SetActive(!ruined);
            if(!active && !view.LightsWereOn)continue;
            if(i!=left && i!=right)
                pivot.localRotation=Quaternion.Euler(0,view.Geometry.Searchlights[i].Heading,0);
        }
        view.LightsWereOn=active;
        if(!active)return;
        // The model stores ship-centre bearings. Resolve parallax only for
        // visible, automatically assigned gunnery targets on those bearings.
        if(view.LightStep!=Session.GameState.scenarioState.dateTime || view.LightTargets==null)
        {
            view.LightStep=Session.GameState.scenarioState.dateTime;
            view.LightTargets=ship.GetFiringToTargets();
        }
        if(port)AimBeam(view,ship,left,true,(float)state.portDirectionDeg);
        if(starboard)AimBeam(view,ship,right,false,(float)state.starboardDirectionDeg);
    }

    static int ChooseLamp(ShipView view,bool port,float bearing,int skip)
    {
        float best=float.MaxValue;
        int result=-1;
        for(int i=0;i<view.Lamps.Length;i++)
        {
            var lamp=view.Geometry.Searchlights[i];
            float side=port?-lamp.Base.X:lamp.Base.X;
            if(i==skip||side<-.05f)continue;
            float score=Mathf.Abs(Mathf.DeltaAngle(lamp.Heading,bearing))+(side<.05f?180:0);
            if(score<best){best=score;result=i;}
        }
        return result;
    }

    void AimBeam(ShipView view,ShipLog ship,int index,bool port,float bearing)
    {
        var rotation=view.Model.rotation*Quaternion.Euler(0,bearing,0);
        var lamp=index>=0?view.Lamps[index]:null;
        Vector3 lens;
        if(lamp)lens=lamp.position;
        else
        {
            var eye=view.Geometry.Layout.Observer;
            float wing=NavalShipMesh.Dimensions(ship.shipClass).Beam*.36f;
            lens=view.Model.TransformPoint(port?-wing:wing,(float)eye.Z+.6f,(float)eye.Y);
        }
        if(ship.doctrine?.GetSearchlightAutomaticType()==AutomaticType.Automatic)
            foreach(var target in view.LightTargets)
            {
                if(!Session.CanDisplay(target) || !target.IsOnMap())continue;
                var delta=DisplayPosition(target)-view.Model.position;
                if(delta.sqrMagnitude>LightRange*LightRange ||
                    Vector3.Angle(delta,rotation*Vector3.forward)>1)continue;
                var aim=DisplayPosition(target)-lens;
                aim.y=0;
                if(Vector3.Angle(aim,rotation*Vector3.forward)<NavalUtils.SearchlightSectorSweepDeg*.5)
                    rotation=Quaternion.LookRotation(aim);
                break;
            }
        float radius=.4f*view.Model.localScale.x;
        if(lamp)
        {
            lamp.rotation=rotation;
            lens=lamp.TransformPoint(0,1.65f,.46f);
            radius=lamp.lossyScale.x*.525f;
        }
        if(beamCount==beams.Count)
        {
            if(!beamMaterial)
            {
                beamMaterial=new Material(Resources.Load<Shader>("Naval/Searchlight"));
                beamMesh=CreateBeamMesh();
            }
            var node=Child("Searchlight beam",lineRoot.parent);
            node.gameObject.AddComponent<MeshFilter>().sharedMesh=beamMesh;
            var renderer=node.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=beamMaterial;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            beams.Add(node);
        }
        var beam=beams[beamCount++];
        beam.gameObject.SetActive(true);
        beam.gameObject.layer=view.ModelLayer;
        beam.SetPositionAndRotation(lens,rotation);
        // The beam stays in world metres even when the model scale is exaggerated.
        beam.localScale=new Vector3(radius,radius,LightRange);
    }

    void FinishSearchlights()
    {
        for(int i=beamCount;i<previousBeamCount;i++)beams[i].gameObject.SetActive(false);
        // The analytic volume stops at opaque geometry, including the ocean.
        if(beamCount>0||previousBeamCount>0)
        {
            if(ViewCamera)Depth(ViewCamera);
            if(previewCamera)Depth(previewCamera);
        }
        previousBeamCount=beamCount;
        void Depth(Camera camera)
        {
            camera.GetUniversalAdditionalCameraData().requiresDepthOption=beamCount>0&&!camera.orthographic
                ? CameraOverrideOption.On : CameraOverrideOption.UsePipelineSettings;
        }
    }
    void ResetSearchlights()
    {
        beamCount=0;FinishSearchlights();
        foreach(var beam in beams)if(beam)Destroy(beam.gameObject);
        beams.Clear();
        Destroy(beamMaterial);beamMaterial=null;
        Destroy(beamMesh);beamMesh=null;
    }

    void ApplySearchlights(Camera camera)
    {
        int count=camera.orthographic?0:beamCount;
        if(count>0)
        {
            if(count>MaxSurfaceLights)
            {
                nearbyLights.Clear();
                for(int i=0;i<count;i++)
                {
                    var beam=beams[i];
                    var offset=camera.transform.position-beam.position;
                    var nearest=beam.forward*Mathf.Clamp(Vector3.Dot(offset,beam.forward),0,LightRange);
                    nearbyLights.Add(((offset-nearest).sqrMagnitude,i));
                }
                nearbyLights.Sort();
            }
            for(int i=0;i<Math.Min(count,MaxSurfaceLights);i++)
            {
                var beam=beams[count>MaxSurfaceLights?nearbyLights[i].index:i];
                var pos=beam.position;
                var dir=beam.forward;
                lampPositions[i]=new Vector4(pos.x,pos.y,pos.z,beam.localScale.x);
                lampDirections[i]=new Vector4(dir.x,dir.y,dir.z,1/LightRange);
            }
        }
        void Apply(Material material)
        {
            if(!material)return;
            material.SetInt("_LampCount",Math.Min(count,MaxSurfaceLights));
            if(count==0)return;
            material.SetVectorArray("_LampPosition",lampPositions);
            material.SetVectorArray("_LampDirection",lampDirections);
        }
        Apply(shipMaterial);Apply(seaMaterial);Apply(particleMaterial);Apply(funnelMaterial);
    }

    void DrawSearchlightSectors(ShipLog ship,Vector3 origin)
    {
        if(!LightsOn(ship))return;
        var state=ship.searchLightHits;
        if(state.portEnabled)Sector((float)state.portDirectionDeg);
        if(state.starboardEnabled)Sector((float)state.starboardDirectionDeg);
        void Sector(float bearing)
        {
            const float sweep=(float)NavalUtils.SearchlightSectorSweepDeg;
            float azimuth=DisplayHeading(ship)+bearing;
            var tint=new Color(1,.86f,.43f,.78f);
            var previous=origin;
            float width=ChartMetersPerPixel*1.4f;
            for(int i=0;i<=12;i++)
            {
                var angle=azimuth+sweep*(i/12f-.5f);
                var next=origin+Quaternion.Euler(0,angle,0)*Vector3.forward*LightRange;
                Line(previous,next,tint,width,ChartOverlayLayer);
                previous=next;
            }
            Line(previous,origin,tint,width,ChartOverlayLayer);
        }
    }

    // A closed envelope bounds the pixels used to integrate the airborne
    // light. Four extra vertices form the camera-facing glare at its origin.
    static Mesh CreateBeamMesh()
    {
        const int sides=20;
        var vertices=new List<Vector3>();
        var uv=new List<Vector2>();
        var triangles=new List<int>();
        for(int i=0;i<sides;i++)
        {
            float a=i*2*Mathf.PI/sides;
            var radial=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
            vertices.Add(radial);vertices.Add(radial+Vector3.forward);
            uv.Add(Vector2.zero);uv.Add(Vector2.zero);
            int j=i*2,k=(j+2)%(2*sides);
            triangles.AddRange(new[]{j,k,j+1,k,k+1,j+1});
            if(i>0&&i<sides-1)triangles.AddRange(new[]{0,k,j,1,j+1,k+1});
        }
        int q=vertices.Count;
        for(int i=0;i<4;i++)
        {
            vertices.Add(Vector3.zero);
            uv.Add(new Vector2(i%2==0?-1:1,i<2?-1:1));
        }
        triangles.AddRange(new[]{q,q+1,q+2,q+2,q+1,q+3});
        var mesh=new Mesh{name="Searchlight envelope and glare"};
        mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);
        // Shader widens the envelope independently of the physical lens size.
        mesh.bounds=new Bounds(Vector3.forward*.5f,new Vector3(10000,10000,1.05f));
        mesh.UploadMeshData(true);
        return mesh;
    }
}
