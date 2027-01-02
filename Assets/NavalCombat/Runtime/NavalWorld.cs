using NavalCombat.Application;
using NavalCombat.Avalonia.Controls;
using NavalCombat.Avalonia.Services;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.Rendering;
using NVector3 = System.Numerics.Vector3;

namespace NavalCombat.Unity
{

public sealed partial class NavalWorld : MonoBehaviour
{
    public Camera ViewCamera { get; private set; }
    public string ViewMode { get; private set; } = "3D";
    public float DisplayScale = 1;
    public bool Follow;
    public bool BridgeLock,BridgeLabels=true;
    public float BridgeHeight;
    public string BridgeTargetId;
    public string BridgeObserverId;
    public int SceneStyle;
    public GunneryVisualMode ProjectileMode=GunneryVisualMode.ProjectilesWithTrails;
    public string SelectedId;
    internal Color SelectionColor = new Color32(34,197,94,255);
    public readonly GunneryVisualTracker Gunfire = new();
    public BattleSession Session;
    int paintYear;
    double originLat, originLon;
    Vector3 focus;
    float distance = 10000, yaw, pitch, bridgeYaw, bridgePitch;
    internal (Vector3 focus, float distance, Vector2 angles) MapView => (focus, distance, new Vector2(yaw, pitch));
    readonly Dictionary<float[], Mesh> meshes = new();
    Material shipMaterial, seaMaterial, lineMaterial;
    Mesh oceanMesh;
    readonly List<LineRenderer> effects = new();
    int usedEffects;

    internal static Material CreateShipMaterial() => new(Resources.Load<Shader>("Naval/ShipVertexColor"));

    void Awake()
    {
        SetupWorldHierarchy();
        ViewCamera = new GameObject("Naval camera", typeof(Camera)).GetComponent<Camera>();
        ViewCamera.transform.SetParent(EnvironmentRoot,false);
        ViewCamera.clearFlags = CameraClearFlags.SolidColor;
        ViewCamera.backgroundColor = new Color(.69f, .75f, .77f);
        ViewCamera.nearClipPlane = .15f;
        ViewCamera.farClipPlane = 250000;
        shipMaterial = CreateShipMaterial();
        seaMaterial = new Material(Resources.Load<Shader>("Naval/Ocean"));
        lineMaterial = new Material(Resources.Load<Shader>("Naval/EffectLine"));
        SetupOcean();
        SetupSky(ViewCamera);
    }
    public Vector3 Project(double lat, double lon) => new((float)(Math.IEEERemainder(lon-originLon,360)*111320*Math.Cos(originLat*Math.PI/180)), 0, (float)((lat-originLat)*111320));
    public LatLon Unproject(Vector3 p) => new(originLat + p.z/111320d, originLon+p.x/(111320d*Math.Cos(originLat*Math.PI/180)));
    public void Attach(BattleSession session)
    {
        EndDeckWalk();
        chartRepresentations.Clear();
        ResetGunneryEffects();
        ResetWakes();
        ResetShipViews();
        ResetShipPreview();
        foreach(var mesh in meshes.Values)Destroy(mesh);meshes.Clear();
        AttachMotion(session);Session = session; Gunfire.Reset();
        // Freeze inherited colours before ships can be detached or reassigned.
        var scenario=session.GameState.scenarioState;
        var start=scenario.beginDateTime==default?scenario.dateTime:scenario.beginDateTime;
        paintYear=start==default?0:session.ToScenarioTime(start).Year;
        foreach(var ship in session.GameState.shipLogs)
            if(ship.paintScheme==ShipPaintScheme.Auto && ship.shipClass!=null)
                ship.paintScheme=ShipPaintRules.Battle(ship,paintYear);
        ResetTracks();
        ResetRangeOverlays();
        var ships=session.GameState.shipLogsOnMap.ToList();
        originLat=ships.Count>0?ships.Average(s=>s.position.LatDeg):0;
        originLon=ships.Count>0?ships[0].position.LonDeg:0;
        SelectedId=null;
    }
    internal void FrameBattleStart(bool campaign, ShipLog flagship)
    {
        SetMode("3D");
        yaw=0;
        pitch=52;
        if (!campaign)
        {
            Fit();
            return;
        }

        // Frame only the player's formation, including when the enemy is still hidden.
        var ships = Session.GameState.shipLogsOnMap.Where(s => Session.IsPlayerSideMember(s)).ToList();
        if (ships.Count == 0)
        {
            Fit();
            return;
        }
        if (!ships.Contains(flagship)) flagship = ships[0];
        float heading = DisplayHeading(flagship);
        var course = Quaternion.Euler(0, heading, 0);
        var inverse = Quaternion.Inverse(course);
        var origin = DisplayPosition(flagship);
        var formation = new Bounds(Vector3.zero, Vector3.zero);
        foreach (var ship in ships)
            formation.Encapsulate(inverse * (DisplayPosition(ship) - origin));
        var stern = origin + course * new Vector3(formation.center.x, 0, formation.min.z);

        // A slight quartering angle separates ships in line astern. Reserve space
        // for the side panels and pull back for formations in multiple columns.
        float aspect = ViewCamera.aspect;
        yaw = heading + Mathf.Min(16f, 9f * aspect);
        pitch = 5f;
        var bearing = Quaternion.Euler(0, yaw, 0);
        float setback = Mathf.Max(1650f, formation.size.x / (0.36f * aspect));
        float height = setback * 0.37f;
        var eye = stern + bearing * new Vector3(0.035f * aspect * setback, height, -setback);
        // Place the orbit pivot on the sea where the sight line meets it.
        distance = height / Mathf.Sin(pitch * Mathf.Deg2Rad);
        focus = eye + Quaternion.Euler(pitch, yaw, 0) * Vector3.forward * distance;
    }
    public void Fit()
    {
        var points=Session?.GameState?.shipLogsOnMap.Where(Session.CanDisplay).Select(s=>DisplayPosition(s)).ToList();
        if(points==null || points.Count==0)return;
        var bounds=new Bounds(points[0],Vector3.zero); foreach(var p in points)bounds.Encapsulate(p);
        focus=bounds.center; distance=Mathf.Clamp(Mathf.Max(bounds.size.x/ViewCamera.aspect,bounds.size.z)*1.3f+1500,500,150000);
    }
    public void CenterOn(ShipLog ship)=>focus=DisplayPosition(ship);
    internal void CenterOn(ShipLog ship, float viewDistance)
    {
        CenterOn(ship);
        distance = viewDistance;
    }
    public void OnVisibilityChanged()
    {
        queuedShots.Clear();queuedLaunches.Clear();Gunfire.Reset();ResetGunneryEffects();
        beamCount=0;FinishSearchlights();
        if(ViewMode=="Bridge" && Session.HasPlayerFog && !Session.IsPlayerSideMember(Session.GameState.shipLogs.FirstOrDefault(s=>s.objectId==BridgeObserverId)))SetMode("Chart");
        BridgeTargetId=null;
    }
    public void SetMode(string mode)
    {
        if(mode=="Bridge")
        {
            var ship=Session?.GameState?.shipLogs.FirstOrDefault(s=>s.objectId==SelectedId);
            if(Session?.HasPlayerFog==true && !Session.CanInspect(ship))return;
            BridgeObserverId=SelectedId;
        }
        EndDeckWalk();
        ViewMode=mode;bridgeYaw=bridgePitch=0;
    }
    public void BridgeAhead(){bridgeYaw=bridgePitch=0;}
    public void ResetView()
    {
        yaw=0;
        if(ViewMode=="Chart")return;
        SetMode("3D");
        pitch=89;
    }
    public void Pan(Vector2 delta)
    {
        if (walker!=null)
        {
            walker.Yaw+=delta.x*.2f;
            walker.Pitch=Mathf.Clamp(walker.Pitch-delta.y*.18f,-8,70);
            return;
        }
        if(ViewMode=="Bridge") {bridgeYaw+=delta.x*.2f; bridgePitch=Mathf.Clamp(bridgePitch-delta.y*.15f,-75,75);return;}
        PanMap(-delta / Math.Max(100,Screen.height));
    }
    void PanMap(Vector2 offset)
    {
        var right=ViewCamera.transform.right; var forward=Vector3.ProjectOnPlane(ViewCamera.transform.up,Vector3.up).normalized;
        focus+=(right*offset.x + forward*offset.y)*distance;
        Follow=false;
    }
    internal void NavigateMap(Vector2 direction,int turn,int tilt,float seconds)
    {
        const float panPerSecond=.6f, yawPerSecond=90f, pitchPerSecond=45f;
        if(direction!=Vector2.zero)PanMap(direction.normalized*(panPerSecond*seconds));
        yaw+=turn*yawPerSecond*seconds;
        if(tilt!=0)Tilt(tilt*pitchPerSecond*seconds);
    }
    void Tilt(float degrees)=>pitch=Mathf.Clamp(pitch+degrees,5,89);
    public void Orbit(Vector2 delta) { yaw+=delta.x*.2f; Tilt(-delta.y*.2f); }
    public void Zoom(float delta)
    {
        if(walker!=null)walker.Distance=Mathf.Clamp(walker.Distance*Mathf.Exp(-delta*.12f),1,7);
        else if(ViewMode=="Bridge")ViewCamera.fieldOfView=Mathf.Clamp(ViewCamera.fieldOfView*Mathf.Exp(-delta*.12f),8,75);
        else distance=Mathf.Clamp(distance*Mathf.Exp(-delta*.12f),80,150000);
    }
    public ShipLog Pick(Vector2 screen,float minimumScreenRadius=0)
    {
        ShipLog best=null;float nearest=float.PositiveInfinity,nearestDepth=float.PositiveInfinity;
        foreach(var ship in Session?.GameState?.shipLogsOnMap ?? Enumerable.Empty<ShipLog>())
        {
            if(!Session.CanDisplay(ship))continue;
            var center=DisplayPosition(ship)+Vector3.up*3;
            var projected=ViewCamera.WorldToScreenPoint(center);
            if(projected.z<=ViewCamera.nearClipPlane)continue;
            float radius=SelectionRadius(ship);
            bool inside=false;
            var previous=ViewCamera.WorldToScreenPoint(center+Vector3.forward*radius);
            for(int i=1;i<=32;i++)
            {
                float angle=i*Mathf.PI/16;
                var current=ViewCamera.WorldToScreenPoint(center+new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*radius);
                if(current.z>0 && previous.z>0 && (current.y>screen.y)!=(previous.y>screen.y) &&
                    screen.x<(previous.x-current.x)*(screen.y-current.y)/(previous.y-current.y)+current.x)inside=!inside;
                previous=current;
            }
            float screenDistance=(screen-new Vector2(projected.x,projected.y)).sqrMagnitude;
            if(!inside&&(minimumScreenRadius<=0||screenDistance>minimumScreenRadius*minimumScreenRadius))continue;
            if(screenDistance<nearest || Mathf.Approximately(screenDistance,nearest)&&projected.z<nearestDepth)
            {best=ship;nearest=screenDistance;nearestDepth=projected.z;}
        }
        return best;
    }
    float SelectionRadius(ShipLog ship)=>ViewMode=="Chart"?ChartSelectionRadius(ship):Mathf.Max(80,distance*.012f);
    float ShipScale(ShipLog ship)=>ViewMode=="Bridge"?1:DisplayScale;
    public bool SeaPoint(Vector2 screen,out LatLon point)
    {
        var ray=ViewCamera.ScreenPointToRay(screen);var plane=new Plane(Vector3.up,Vector3.zero);
        if(plane.Raycast(ray,out var enter)){point=Unproject(ray.GetPoint(enter));return true;} point=null;return false;
    }
    Mesh GetMesh(float[] raw)
    {
        if(meshes.TryGetValue(raw,out var found))return found;
        var mesh=BuildShipMesh(raw);
        meshes.Add(raw,mesh);
        return mesh;
    }
    public static Mesh BuildShipModel(ShipClass design,ShipPaintScheme scheme=ShipPaintScheme.Auto,
        int year=0,CoreUtils.Country owner=CoreUtils.Country.General)
    {
        return BuildShipMesh(new ShipLayoutMesh.Model(design,scheme,year,owner).Raw(),9);
    }

    internal static Mesh BuildShipMesh(float[] raw,int actualStride=MeijiPolitics.Rendering.SketchMesh.Stride)
    {
        var count=raw.Length/actualStride; var vertices=new Vector3[count];var colors=new Color[count];var triangles=new int[count];var bary=new List<Vector3>();
        for(int i=0;i<count;i++)bary.Add(i%3==0?Vector3.right:i%3==1?Vector3.up:Vector3.forward);
        for(int i=0;i<count;i++) {int j=i*actualStride;vertices[i]=new(raw[j],raw[j+2],raw[j+1]);colors[i]=new(raw[j+3],raw[j+4],raw[j+5]);triangles[i]=i;}
        for(int i=0;i+2<count;i+=3)(triangles[i+1],triangles[i+2])=(triangles[i+2],triangles[i+1]);
        var mesh=new Mesh {name="Historical ship geometry",indexFormat=IndexFormat.UInt32};mesh.vertices=vertices;mesh.colors=colors;mesh.SetUVs(0,bary);mesh.triangles=triangles;mesh.RecalculateNormals();mesh.RecalculateBounds();
        return mesh;
    }
    void Line(Vector3 a,Vector3 b,Color color,float width,int layer=0)
    {
        if(usedEffects==effects.Count){var go=new GameObject($"Line slot {effects.Count:000}",typeof(LineRenderer));go.transform.SetParent(lineRoot,false);var l=go.GetComponent<LineRenderer>();l.sharedMaterial=lineMaterial;l.positionCount=2;effects.Add(l);}
        var line=effects[usedEffects++];line.gameObject.SetActive(true);line.gameObject.layer=layer;line.startColor=line.endColor=color;
        line.startWidth=line.endWidth=width;line.SetPosition(0,a);line.SetPosition(1,b);
    }

    Color OverlayColor(Color color)
    {
        color.a = ViewMode == "3D" ? .58f : 1f;
        return color;
    }

    float OverlayMetersPerPixel(Vector3 position)
    {
        if (ViewCamera.orthographic) return ChartMetersPerPixel;
        float depth = Mathf.Max(1, ViewCamera.WorldToViewportPoint(position).z);
        return 2 * depth * Mathf.Tan(ViewCamera.fieldOfView * Mathf.Deg2Rad * .5f) / Mathf.Max(1, ViewCamera.pixelHeight);
    }

    float OverlayHeight(float chartHeight) => ViewMode == "3D"
        ? chartHeight + WaveHeights[Math.Clamp(Session.GameState.scenarioState.seaStateBeaufort, 0, 12)] * .5f
        : chartHeight;
    void LateUpdate()
    {
        if(Session?.GameState==null)return;
        AdvancePresentation();
        UpdateOcean();
        shipMaterial.SetFloat("_Style",SceneStyle);
        var selected=Session.GameState.shipLogs.FirstOrDefault(s=>s.objectId==(ViewMode=="Bridge"?BridgeObserverId:SelectedId));
        if(selected!=null && !Session.CanDisplay(selected))selected=null;
        if(ViewMode=="Bridge" && selected!=null && (!selected.IsOnMap() || selected.operationalState==ShipOperationalState.FloodingObstruction))
        {
            CenterOn(selected,Mathf.Max(200,NavalShipMesh.Dimensions(selected.shipClass).Length*DisplayScale*2));
            SetMode("3D");
        }
        if(selected!=null && !selected.IsOnMap())selected=null;
        if(Follow && selected!=null)CenterOn(selected);
        if (walker!=null && (!CanWalkDeck(selected) || !walker.Valid || walker.TimedOut))
        {
            EndDeckWalk(walker.TimedOut);
            if (selected?.IsOnMap()!=true) SetMode("Chart");
        }
        if(ViewMode=="Bridge" && selected==null)SetMode("Chart");
        ViewCamera.orthographic=ViewMode=="Chart";
        if(ViewMode=="Bridge")
        {
            var eye=NavalShipMesh.BridgeEye(selected.shipClass);
            var rotation=Quaternion.Euler(0,DisplayHeading(selected),0);
            ViewCamera.transform.position=DisplayPosition(selected)+rotation*new Vector3(eye.X,eye.Z+BridgeHeight,eye.Y);
            ViewCamera.transform.rotation=Quaternion.Euler(bridgePitch,DisplayHeading(selected)+bridgeYaw,0);
            var target=Session.GameState.shipLogsOnMap.FirstOrDefault(s=>s.objectId==BridgeTargetId);
            if(target!=null && !Session.CanDisplay(target)){BridgeTargetId=null;target=null;}
            if(BridgeLock&&target!=null)ViewCamera.transform.LookAt(DisplayPosition(target)+Vector3.up*8);
        }
        else
        {
            ViewCamera.fieldOfView=55; ViewCamera.orthographicSize=distance*.5f;
            ViewCamera.transform.rotation=Quaternion.Euler(ViewMode=="Chart"?90:pitch,yaw,0);
            ViewCamera.transform.position=focus-ViewCamera.transform.forward*distance;
        }
        UpdateShipViews();
        if (walker!=null && walker.Valid) walker.Tick(ViewCamera);
        UpdateWakes();
        UpdateTracks();
        if(!Session.IsReplay)UpdateRangeOverlay(selected);
        usedEffects=0;
        var lineWidth=Mathf.Max(1,distance/1600);
        if(!Session.IsReplay && ViewMode!="Bridge")
            foreach(var ship in Session.GameState.shipLogsOnMap)
                if(ship.IsManeuverLeader() && (Session.IsObserverMode || Session.IsPlayerSideMember(ship)))
                    DrawCourseOrder(ship,DisplayPosition(ship)+Vector3.up*OverlayHeight(3));
        if(selected!=null)
        {
            var p=DisplayPosition(selected)+Vector3.up*OverlayHeight(3);
            if(!Session.IsReplay && ViewMode=="Chart" && Session.CanInspect(selected))DrawSearchlightSectors(selected,p);
            if(!Session.IsReplay && ViewMode!="Bridge" && Session.CanInspect(selected))DrawSelectedFireLines(selected,p);
            if(ViewMode!="Bridge")
            {
                var radius=SelectionRadius(selected);
                for(int i=0;i<32;i++){float a=i*Mathf.PI/16,b=(i+1)*Mathf.PI/16;Line(p+new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*radius,p+new Vector3(Mathf.Sin(b),0,Mathf.Cos(b))*radius,OverlayColor(SelectionColor),lineWidth,ChartOverlayLayer);}
            }
            if(!Session.IsReplay && Session.CanInspect(selected) && selected.HasManualRoute())
            {
                var color=OverlayColor(Color.white);
                foreach(var waypoint in selected.manualRoute)
                {
                    var q=Project(waypoint.LatDeg,waypoint.LonDeg)+Vector3.up*OverlayHeight(3);
                    Line(p,q,color,lineWidth,ChartOverlayLayer);
                    // Keep waypoints visible even when successive legs are collinear.
                    float size=5*OverlayMetersPerPixel(q);
                    var half=ViewCamera.transform.right*(size*.5f);
                    Line(q-half,q+half,color,size,ChartOverlayLayer);
                    p=q;
                }
            }
        }

        UpdateGunneryEffects();
        foreach(var shot in Gunfire.ActiveShells.Take(ProjectileMode==GunneryVisualMode.None?0:300))
        {
            if(!Session.CanPresentShot(shot.Shot))continue;
            var a=Project(shot.Shot.ShooterLatitudeDeg,shot.Shot.ShooterLongitudeDeg)+Vector3.up*10;
            var b=Project(shot.Shot.TargetLatitudeDeg,shot.Shot.TargetLongitudeDeg)+Vector3.up*10;
            if(shotEffects.TryGetValue(shot,out var effect)){a=effect.Start;b=effect.End;}
            RenderShell(a,b,(float)shot.Progress);
        }
        DrawTorpedoes(lineWidth);
        for(int i=usedEffects;i<effects.Count;i++)effects[i].gameObject.SetActive(false);
    }
    static Vector3 ShellArc(Vector3 start,Vector3 end,float progress)
        =>Vector3.Lerp(start,end,progress)+Vector3.up*Mathf.Sin(progress*Mathf.PI)*Mathf.Min(200,(end-start).magnitude*.04f);

    void DrawCourseOrder(ShipLog ship,Vector3 origin)
    {
        float pixel=OverlayMetersPerPixel(origin);
        var direction=Quaternion.Euler(0,(float)ship.desiredHeadingDeg,0)*Vector3.forward;
        float length=ViewMode=="Chart" ? ChartSelectionRadius(ship)*2 :
            Mathf.Max(NavalShipMesh.Dimensions(ship.shipClass).Length*DisplayScale*1.3f,36*pixel);
        var tip=origin+direction*length;
        var courseColor=OverlayColor(new Color(1,.78f,.16f));
        Line(origin,tip,courseColor,1.5f*pixel,ChartOverlayLayer);
        var side=Vector3.Cross(Vector3.up,direction);
        Line(tip,tip-direction*9*pixel+side*4*pixel,courseColor,1.5f*pixel,ChartOverlayLayer);
        Line(tip,tip-direction*9*pixel-side*4*pixel,courseColor,1.5f*pixel,ChartOverlayLayer);
    }

    void DrawSelectedFireLines(ShipLog ship,Vector3 origin)
    {
        float pixel=OverlayMetersPerPixel(origin);
        foreach(var target in ship.GetFiringToTargets())
        {
            if(!target.IsOnMap() || !Session.CanDisplay(target))continue;
            var end=DisplayPosition(target)+Vector3.up*OverlayHeight(3);
            var delta=end-origin;float distance=delta.magnitude;
            var step=delta.normalized;
            float dash=Mathf.Max(8*pixel,distance/200);
            for(float offset=0;offset<distance;offset+=dash*1.6f)
                Line(origin+step*offset,origin+step*Mathf.Min(distance,offset+dash),OverlayColor(new Color(1,.32f,.2f)),pixel,ChartOverlayLayer);
        }
    }

    void RenderShell(Vector3 start,Vector3 end,float progress)
    {
        RenderShellForCamera(start,end,progress,ViewCamera,ChartOverlayLayer);
        if(previewCamera!=null && previewCamera.enabled)
            RenderShellForCamera(start,end,progress,previewCamera,PreviewLayer);
    }

    void RenderShellForCamera(Vector3 start,Vector3 end,float progress,Camera camera,int layer)
    {
        var head=ShellArc(start,end,progress);
        float depth=camera.WorldToViewportPoint(head).z;
        if(depth<=camera.nearClipPlane || depth>camera.farClipPlane)return;
        float metersPerPixel=(camera.orthographic?2*camera.orthographicSize:
            2*depth*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f))/Mathf.Max(1,camera.pixelHeight);
        if(ProjectileMode==GunneryVisualMode.ProjectilesWithTrails && progress>0)
        {
            // Both ends must lie on the same arc. The old tail omitted altitude,
            // drawing a long rod down toward the sea instead of a flight trail.
            float step=Mathf.Min(progress,.001f);
            float tangentLength=Vector3.Distance(head,ShellArc(start,end,progress-step))/step;
            float tailStep=Mathf.Min(.1f,Mathf.Min(175,120*metersPerPixel)/Mathf.Max(.001f,tangentLength));
            var tail=ShellArc(start,end,Mathf.Max(0,progress-tailStep));
            Line(tail,head,new Color(1,.88f,.55f),metersPerPixel,layer);
            var trail=effects[usedEffects-1];
            trail.startColor=new Color(1,.88f,.55f,0);trail.endColor=new Color(1,.88f,.55f,.75f);
            trail.startWidth=0;trail.endWidth=metersPerPixel;
        }
        // A separate camera-facing bright point remains visible with trails disabled.
        var half=camera.transform.up*metersPerPixel;
        Line(head-half,head+half,new Color(1,1,.85f),2*metersPerPixel,layer);
    }
    void OnDestroy(){EndDeckWalk();DetachMotion();Destroy(oceanMesh);Destroy(skyMaterial);Destroy(particleMaterial);Destroy(flameMesh);Destroy(flameMaterial);DisposeShipPreview();ResetWakes();ResetShipViews();Destroy(wakeMaterial);DisposeChartMarkers();foreach(var mesh in meshes.Values)Destroy(mesh);Destroy(shipMaterial);Destroy(seaMaterial);Destroy(lineMaterial);}
}

}
