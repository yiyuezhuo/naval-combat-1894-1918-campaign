using static NavalCombat.Unity.ShipyardController;
using NavalCombat.Application.Editing;
using NavalCombat.Avalonia.Controls;
using NavalCombat.Avalonia.Services;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed class ShipyardPreview : MonoBehaviour
{
    const int Layer=29;
    ShipyardController owner;
    readonly KeyboardZoom keyboardZoom=new();
    Image viewport,plan;
    VisualElement overlay;
    Camera cameraView;
    RenderTexture texture;
    Texture2D bitmap;
    GameObject modelRoot;
    Mesh mesh;
    Material material;
    Mesh seaMesh;
    Material seaMaterial,skyMaterial;
    RenderParams seaRender;
    ShipClassGraphicLayout layout;
    readonly Dictionary<Collider,string> colliders=new();
    readonly Dictionary<Collider,string> structureColliders=new();
    readonly List<Mesh> pickMeshes=new();
    string selectedStructure;
    float length=100,beam=16,yaw=225,pitch=32,zoom=1,nextRefresh;
    float tallRigMargin,yardExtent;
    Vector3 target;
    bool dirty=true,placing,exact,dragging,draggingView,topView;
    int pointerId=-1,axis=-1;
    Vector2 last;
    MountRecord selected;
    MountLocation hover=MountLocation.NotSpecified;
    public int RenderRevision {get;private set;}
    public void Initialize(ShipyardController controller,Image view,Image top)
    {
        owner=controller;viewport=view;plan=top;
        var cameraObject=new GameObject("Shipyard preview camera",typeof(Camera));cameraObject.transform.SetParent(transform);
        cameraView=cameraObject.GetComponent<Camera>();cameraView.cullingMask=1<<Layer;cameraView.clearFlags=CameraClearFlags.SolidColor;cameraView.backgroundColor=new Color(.075f,.13f,.18f);cameraView.nearClipPlane=.1f;cameraView.farClipPlane=3000;
        material=NavalWorld.CreateShipMaterial();
        seaMesh=NavalWorld.CreateOceanMesh();
        seaMaterial=new Material(Resources.Load<Shader>("Naval/Ocean"));
        skyMaterial=new Material(Resources.Load<Shader>("Naval/Sky"));
        cameraObject.AddComponent<Skybox>().material=skyMaterial;
        // Use the battlefield's colour pass with fixed daylight for comparing designs.
        var sun=new Vector3(-.4f,.8f,-.5f).normalized;
        foreach(var surface in new[]{material,seaMaterial,skyMaterial})
            NavalWorld.SetSun(surface,sun,new Color(1,.96f,.86f),new Color(.24f,.29f,.36f),1,VisibilityDescription.Clear);
        seaRender=new RenderParams(seaMaterial){camera=cameraView,layer=Layer,worldBounds=seaMesh.bounds,shadowCastingMode=ShadowCastingMode.Off};
        overlay=new VisualElement{pickingMode=PickingMode.Ignore};overlay.AddToClassList("yard-overlay");viewport.Add(overlay);overlay.generateVisualContent+=DrawOverlay;
        viewport.RegisterCallback<GeometryChangedEvent>(_=>Resize());
        viewport.RegisterCallback<PointerDownEvent>(Down);viewport.RegisterCallback<PointerMoveEvent>(Move);
        viewport.RegisterCallback<PointerUpEvent>(Up);viewport.RegisterCallback<PointerCancelEvent>(_=>Suspend());viewport.RegisterCallback<PointerCaptureOutEvent>(_=>{dragging=draggingView=false;pointerId=-1;});
        viewport.RegisterCallback<WheelEvent>(e=>{if(owner.Modal)return;ZoomView(e.delta.y);e.StopPropagation();});
        viewport.focusable=true;viewport.RegisterCallback<KeyDownEvent>(e=>{if(e.keyCode==KeyCode.Escape)StopPlacement();});
        Resize();RequestRefresh();
    }
    public void RequestRefresh()=>dirty=true;
    public void ResetView(){topView=false;yaw=225;pitch=32;zoom=1;target=Vector3.zero;CameraPose();}
    public void TopView(){topView=true;yaw=270;pitch=89;zoom=1;target=Vector3.zero;CameraPose();}
    public void Suspend(){if(pointerId>=0)viewport.ReleasePointer(pointerId);dragging=draggingView=false;}
    public void StopPlacement(){Suspend();placing=exact=false;selected=null;selectedStructure=null;hover=MountLocation.NotSpecified;owner.Hint(S("ViewHint"));overlay.MarkDirtyRepaint();}
    public void BeginPlacement(bool precise){StopPlacement();placing=true;exact=precise;owner.Hint(precise?S("ExactHint"):S("GridHint"));}
    public void MoveMount(MountRecord mount){StopPlacement();selected=mount;exact=true;owner.Hint(S("MoveHint"));RequestRefresh();}
    public void MoveStructure(string id){StopPlacement();selectedStructure=id;exact=true;owner.Hint(S("Structure.MoveHint"));RequestRefresh();}
    void Resize()
    {
        int w=Mathf.Clamp(Mathf.RoundToInt(viewport.contentRect.width*1.5f),64,2048),h=Mathf.Clamp(Mathf.RoundToInt(viewport.contentRect.height*1.5f),64,2048);
        // The fine stays can be smaller than a single pixel at the initial zoom.
        var samples=layout?.Parts.Any(p=>p.Rigging?.Length>0)==true?4:1;
        if(texture!=null && texture.width==w && texture.height==h && texture.antiAliasing==samples)return;
        if(texture!=null){cameraView.targetTexture=null;texture.Release();Destroy(texture);}
        texture=new RenderTexture(w,h,24){name="Shipyard preview",antiAliasing=samples};texture.Create();cameraView.targetTexture=texture;viewport.image=texture;CameraPose();
    }
    void ZoomView(float deltaY)
    {
        zoom=Mathf.Clamp(zoom*Mathf.Exp(deltaY*.06f),.15f,4);
        CameraPose();
    }
    void Update()
    {
        if(owner==null || owner.Editing.Ship==null)return;
        if(!owner.Modal && keyboardZoom.TryRead(viewport,out var deltaY))ZoomView(deltaY);
        if(dirty && Time.unscaledTime>=nextRefresh){Rebuild();dirty=false;nextRefresh=Time.unscaledTime+.075f;}
        if(owner.Editing.Ship.type!=ShipType.LandBattery)
        {
            NavalWorld.SetWaveParameters(seaMaterial,2,Time.unscaledTime);
            Graphics.RenderMesh(seaRender,seaMesh,0,Matrix4x4.identity);
        }
        overlay.MarkDirtyRepaint();
    }
    void Rebuild()
    {
        var ship=owner.Editing.Ship;
        var early=NavalPaintPreferences.UseEarly(ship,owner.InspectionYear,owner.InspectionCountry);
        var generated=new ShipLayoutMesh.Model(ship,ShipPaintScheme.NeutralGrey,early,owner.HideFittings);
        layout=generated.Layout;
        owner.ShowLayoutWarnings(layout.Warnings);
        cameraView.clearFlags=ship.type==ShipType.LandBattery?CameraClearFlags.SolidColor:CameraClearFlags.Skybox;
        (length,beam)=NavalShipMesh.Dimensions(ship);
        tallRigMargin=yardExtent=0;
        foreach(var mast in layout.Parts.Where(p=>p.MastSections!=null||p.Yards!=null||p.Rigging!=null))
        {
            tallRigMargin=Mathf.Max(tallRigMargin,((float)(mast.Z+mast.Height)-length*.30f)*.5f);
            if(mast.Yards!=null)
                foreach(var yard in mast.Yards)
                    yardExtent=Mathf.Max(yardExtent,(float)(Math.Abs(mast.X)*beam+yard.span*.5));
        }
        Resize();
        if(modelRoot!=null){modelRoot.SetActive(false);Destroy(modelRoot);}if(mesh!=null)Destroy(mesh);colliders.Clear();structureColliders.Clear();foreach(var pick in pickMeshes)Destroy(pick);pickMeshes.Clear();
        modelRoot=new GameObject("Shipyard vessel");modelRoot.transform.SetParent(transform);modelRoot.layer=Layer;
        var activeIds=owner.Editing.Mounts.Where(owner.ActiveMount).Select(m=>m.objectId).ToHashSet();
        var raw=generated.Raw(p=>activeIds.Contains(p.MountRecordId)||owner.HighlightStructure(p.StructureId));
        mesh=NavalWorld.BuildShipMesh(raw,9);
        mesh.name="Shipyard geometry";
        modelRoot.AddComponent<MeshFilter>().sharedMesh=mesh;
        var renderer=modelRoot.AddComponent<MeshRenderer>();
        renderer.sharedMaterial=material;
        renderer.SetPropertyBlock(NavalWorld.DeckShadows(generated));
        foreach(var part in layout.Parts.Where(p=>!string.IsNullOrEmpty(p.MountRecordId)))
        {
            var go=new GameObject("Pick "+part.MountRecordId);go.layer=Layer;go.transform.SetParent(modelRoot.transform);go.transform.localPosition=World(part);
            var box=go.AddComponent<BoxCollider>();box.center=new(0,Mathf.Max(.5f,(float)part.Height)/2,0);box.size=new(Mathf.Max(1,(float)part.Width*beam),Mathf.Max(1,(float)part.Height),Mathf.Max(1,(float)part.Length*length));colliders.Add(box,part.MountRecordId);
        }
        foreach(var (part,geometry) in generated.StructureGeometry)
        {
            if(geometry.Length==0)continue;
            var go=new GameObject("Pick structure "+part.StructureId);go.layer=Layer;go.transform.SetParent(modelRoot.transform);
            var points=new Vector3[geometry.Length/9];var indices=new int[points.Length];
            for(int i=0;i<points.Length;i++){points[i]=new(geometry[i*9],geometry[i*9+2],geometry[i*9+1]);indices[i]=i;}
            for(int i=0;i+2<indices.Length;i+=3)(indices[i+1],indices[i+2])=(indices[i+2],indices[i+1]);
            var pick=new Mesh{name="Pick structure geometry",vertices=points,triangles=indices};pick.RecalculateBounds();pickMeshes.Add(pick);
            var collider=go.AddComponent<MeshCollider>();collider.sharedMesh=pick;structureColliders.Add(collider,part.StructureId);
        }
        Physics.SyncTransforms();
        if(bitmap!=null)Destroy(bitmap);bitmap=ShipDetailRenderer.RenderClassBitmapFresh(ship,owner.HideFittings);plan.image=bitmap;
        CameraPose();RenderRevision++;
    }
    Vector3 World(ShipGraphicPart p)=>new((float)p.X*beam,(float)p.Z,(float)p.Y*length);
    ShipGraphicPart Part()=>selectedStructure!=null?layout?.Parts.FirstOrDefault(p=>p.StructureId==selectedStructure):selected==null?null:layout?.Parts.FirstOrDefault(p=>p.MountRecordId==selected.objectId);
    void CameraPose()
    {
        if(cameraView==null)return;
        float distance=Mathf.Max(length,beam*2)*.87f*zoom;
        cameraView.orthographic=topView;
        if(topView)
        {
            cameraView.orthographicSize=Mathf.Max(beam*.65f,yardExtent*1.1f,length*.58f/Mathf.Max(.1f,cameraView.aspect))*zoom;
            cameraView.transform.SetPositionAndRotation(target+Vector3.up*distance,Quaternion.LookRotation(Vector3.down,Vector3.left));
            overlay?.MarkDirtyRepaint();return;
        }
        var center=target+Vector3.up*tallRigMargin;
        distance+=tallRigMargin*zoom;
        cameraView.transform.position=center+Quaternion.Euler(pitch,yaw,0)*new Vector3(0,0,-distance);
        cameraView.transform.LookAt(center+Vector3.up*3);
        overlay?.MarkDirtyRepaint();
    }
    Vector2 Screen(Vector3 world)
    {var p=cameraView.WorldToViewportPoint(world);return new(p.x*viewport.contentRect.width,(1-p.y)*viewport.contentRect.height);}
    Ray Ray(Vector2 point)=>cameraView.ViewportPointToRay(new Vector3(point.x/viewport.contentRect.width,1-point.y/viewport.contentRect.height,0));
    bool PlanePoint(Vector2 screen,out Vector3 normalized)
    {
        var ray=Ray(screen);var plane=new Plane(Vector3.up,new Vector3(0,(float)(layout?.Freeboard??4),0));
        if(plane.Raycast(ray,out var d)){var p=ray.GetPoint(d);normalized=new(p.x/beam,p.y,p.z/length);return Mathf.Abs(normalized.x)<=.5f && Mathf.Abs(normalized.z)<=.5f;}
        normalized=default;return false;
    }
    static float SegmentDistance(Vector2 p,Vector2 a,Vector2 b){var v=b-a;return Vector2.Distance(p,a+v*Mathf.Clamp01(Vector2.Dot(p-a,v)/Mathf.Max(.01f,v.sqrMagnitude)));}
    Vector3 Axis(int a)=>a==0?Vector3.right:a==1?Vector3.up:Vector3.forward;
    float HandleLength=>Mathf.Max(6,length*.09f)*zoom;
    void Down(PointerDownEvent e)
    {
        if(owner.Modal)return;viewport.Focus();last=e.localPosition;
        if(e.button is 1 or 2){draggingView=true;pointerId=e.pointerId;viewport.CapturePointer(pointerId);e.StopPropagation();return;}
        if(e.button!=0)return;
        if(exact && Part() is ShipGraphicPart part)
        {
            var origin=World(part);var center=Screen(origin);axis=-1;
            float best=12;
            for(int i=0;i<3;i++){float d=SegmentDistance(last,center,Screen(origin+Axis(i)*HandleLength));if(d<best){best=d;axis=i;}}
            if(Vector2.Distance(last,center)<13)axis=3;
            if(axis>=0){dragging=true;pointerId=e.pointerId;viewport.CapturePointer(pointerId);e.StopPropagation();return;}
        }
        if(!placing)
        {
            var hits=Physics.RaycastAll(Ray(last),3000,1<<Layer).OrderBy(h=>h.distance);
            foreach(var hit in hits)
            {
                if(colliders.TryGetValue(hit.collider,out var id))
                {var m=owner.Editing.Mounts.FirstOrDefault(m=>m.objectId==id);if(m!=null){owner.ActivateMount(m);break;}}
                if(structureColliders.TryGetValue(hit.collider,out var structureId)){owner.ActivateStructure(structureId);break;}
            }
        }
        else if(PlanePoint(last,out var point))
        {
            var m=owner.Place(ShipClassEditing.Location(point.x,point.z),exact,point);
            if(exact){placing=false;selected=m;}RequestRefresh();
        }
        e.StopPropagation();
    }
    void Move(PointerMoveEvent e)
    {
        if(owner.Modal)return;Vector2 current=e.localPosition;var delta=current-last;
        if(draggingView && (e.shiftKey || Keyboard.current?.shiftKey.isPressed==true))
        {
            topView=false;
            yaw+=delta.x*.2f;
            pitch=Mathf.Clamp(pitch+delta.y*.2f,5,89);
            CameraPose();
        }
        else if(draggingView){target-=cameraView.transform.right*delta.x*length*.002f*zoom;target+=cameraView.transform.up*delta.y*length*.002f*zoom;CameraPose();}
        else if(dragging && Part() is ShipGraphicPart part)
        {
            var position=World(part);
            // Read the latest authored point, since mesh refresh is intentionally throttled.
            if(selectedStructure!=null&&owner.Editing.StructurePart(selectedStructure) is {} latest)position=World(latest);
            else if(selected is TorpedoMountRecord t && t.torpedoGraphic.customPosition)position=new((float)t.torpedoGraphic.x*beam,(float)t.torpedoGraphic.z,(float)t.torpedoGraphic.y*length);
            else if(owner.Editing.Graphic(selected) is ShipGraphicMountOverride g)
            {
                if(!g.automaticPosition){position.x=(float)g.x*beam;position.z=(float)g.y*length;}
                if(!g.AutomaticHeight)position.y=(float)g.z;
            }
            if(axis==3)
            {
                var plane=new Plane(Vector3.up,position);var ray=Ray(current);if(plane.Raycast(ray,out var d))position=ray.GetPoint(d);
            }
            else
            {var vector=Screen(position+Axis(axis)*HandleLength)-Screen(position);float distance=Vector2.Dot(delta,vector)/Mathf.Max(.01f,vector.sqrMagnitude)*HandleLength;position+=Axis(axis)*distance;}
            if(selectedStructure!=null)
            {
                owner.Editing.MoveStructure(owner.Editing.Structure(selectedStructure),position.x/beam,position.z/length,position.y,owner.StructureSnap);
                owner.Changed();owner.Hint(S("Structure.MoveHint"));
            }
            else
            {
                if(axis==1 && selected is GunMountRecord)
                {
                    var graphic=owner.Editing.Graphic(selected,true);
                    graphic.heightMode=GunHeightMode.Manual;graphic.z=position.y;
                    owner.Editing.SyncPair(selected);
                }
                else owner.Editing.Move(selected,position.x/beam,position.z/length,position.y,false);
                owner.Changed();hover=selected.mountLocation;
                owner.Hint(S("PositionHint",selected.mountLocationAcronym,position.x,position.z,position.y));
            }
        }
        else if((placing||exact)&&PlanePoint(current,out var p))hover=ShipClassEditing.Location(p.x,p.z);
        last=current;
    }
    void Up(PointerUpEvent e){if(pointerId==e.pointerId){viewport.ReleasePointer(pointerId);pointerId=-1;}dragging=draggingView=false;}
    // Show the exact spar or stay being edited even inside a dense set of shrouds.
    void DrawMastItem(Painter2D painter, ShipGraphicPart part)
    {
        if(owner.ActiveStructure is not { } mast || owner.ActiveMastItem is not { } item)return;
        var origin=World(part);
        double slope=part.LongitudinalSlope;
        bool first=true;
        bool Point((double X,double Y,double Z) v)
        {
            var world=origin+new Vector3((float)v.X,(float)v.Z,(float)v.Y);
            if(cameraView.WorldToViewportPoint(world).z<=cameraView.nearClipPlane)return false;
            if(first)painter.MoveTo(Screen(world));else painter.LineTo(Screen(world));
            first=false;
            return true;
        }
        painter.BeginPath();
        switch(item)
        {
            case ShipRiggingLine line when !owner.HideFittings && line.IsValid && mast.rigging?.Any(v=>ReferenceEquals(v,line))==true:
                for(int i=0;i<=8;i++)if(!Point(line.Point(i/8d,slope)))return;
                break;
            case ShipMastYard yard when yard.IsValid && yard.height<=part.Height+.00001 && mast.yards?.Any(v=>ReferenceEquals(v,yard))==true:
                if(!Point(yard.Tip(-1,slope))||!Point(yard.Tip(1,slope)))return;
                break;
            case ShipMastSection section when part.MastSections!=null && mast.mastSections!=null:
                double z=0;
                foreach(var step in mast.mastSections)
                {
                    double end=z+step.height;
                    if(ReferenceEquals(step,section))
                    {
                        if(!Point((0,z*slope,z))||!Point((0,end*slope,end)))return;
                        break;
                    }
                    z=end;
                }
                break;
        }
        if(first)return;
        var color=painter.strokeColor;
        painter.strokeColor=new Color(1,.39f,.08f);
        painter.lineWidth=3;
        painter.Stroke();
        painter.strokeColor=color;
        painter.lineWidth=2;
    }
    void DrawOverlay(MeshGenerationContext context)
    {
        if(layout==null||cameraView==null)return;var painter=context.painter2D;
        var activeIds=owner.Editing.Mounts.Where(owner.ActiveMount).Select(m=>m.objectId).ToHashSet();
        painter.strokeColor=new Color(.2f,.95f,.85f,.9f);painter.lineWidth=2;
        foreach(var part in layout.Parts.Where(p=>activeIds.Contains(p.MountRecordId)||owner.HighlightStructure(p.StructureId)))
        {
            var origin=World(part);var halfWidth=Mathf.Max(1,(float)(part.Kind==ShipGraphicPartKind.Bridge?Math.Max(part.Width,part.WingWidth):part.Kind==ShipGraphicPartKind.Mast && part.Yards==null?Math.Max(part.Width,part.CrossbarWidth):part.Width)*beam)/2;var halfLength=Mathf.Max(1,(float)part.Length*length)/2;
            var corners=new List<Vector2>();bool behind=false;
            foreach(var x in new[]{-halfWidth,halfWidth})foreach(var z in new[]{-halfLength,halfLength})foreach(var y in new[]{0f,Mathf.Max(.5f,(float)part.Height)})
            {
                var world=origin+new Vector3(x,y,z+(float)part.LongitudinalSlope*y);
                if(cameraView.WorldToViewportPoint(world).z<=cameraView.nearClipPlane){behind=true;break;}
                corners.Add(Screen(world));
            }
            if(part.Yards!=null)
                foreach(var yard in part.Yards)
                    for(int side=-1;side<=1;side+=2)
                    {
                        var tip=yard.Tip(side,part.LongitudinalSlope);
                        var world=origin+new Vector3((float)tip.X,(float)tip.Z,(float)tip.Y);
                        if(cameraView.WorldToViewportPoint(world).z<=cameraView.nearClipPlane)behind=true;
                        else corners.Add(Screen(world));
                    }
            if(behind||corners.Count==0)continue;
            float left=corners.Min(p=>p.x)-5,right=corners.Max(p=>p.x)+5,top=corners.Min(p=>p.y)-5,bottom=corners.Max(p=>p.y)+5;
            float arm=Mathf.Min(10,Mathf.Min(right-left,bottom-top)/3);
            foreach(var (x,dx) in new[]{(left,arm),(right,-arm)})foreach(var (y,dy) in new[]{(top,arm),(bottom,-arm)})
            {painter.BeginPath();painter.MoveTo(new(x+dx,y));painter.LineTo(new(x,y));painter.LineTo(new(x,y+dy));painter.Stroke();}
            if(part.Kind==ShipGraphicPartKind.Mast && part.StructureId==owner.ActiveStructureId)DrawMastItem(painter,part);
        }
        if(owner.MountEditing&&(placing||exact))
        {
            for(int row=0;row<3;row++)for(int col=0;col<3;col++)
            {
                double x=-.5+col/3d,y=.5-row/3d;var loc=(MountLocation)(1+row*3+col);float height=(float)layout.Freeboard+.3f;
                var points=new[]{new Vector3((float)x*beam,height,(float)y*length),new Vector3((float)(x+1d/3)*beam,height,(float)y*length),new Vector3((float)(x+1d/3)*beam,height,(float)(y-1d/3)*length),new Vector3((float)x*beam,height,(float)(y-1d/3)*length)};
                painter.BeginPath();painter.MoveTo(Screen(points[0]));foreach(var p in points.Skip(1))painter.LineTo(Screen(p));painter.ClosePath();
                painter.fillColor=loc==hover?new Color(.1f,.9f,.75f,.32f):new Color(.2f,.65f,.8f,.08f);painter.Fill();painter.strokeColor=new Color(.3f,.8f,.9f,.7f);painter.lineWidth=1;painter.Stroke();
                var center=Screen((points[0]+points[2])/2);context.DrawText(MountRecord.mountLocationAcronymMap[loc],center,12,Color.white,null);
            }
        }
        if(exact && Part() is ShipGraphicPart selectedPart)
        {
            var origin=World(selectedPart);var colors=new[]{new Color(1,.3f,.25f),Color.green,new Color(.3f,.65f,1)};
            for(int i=0;i<3;i++){painter.strokeColor=colors[i];painter.lineWidth=5;painter.BeginPath();painter.MoveTo(Screen(origin));painter.LineTo(Screen(origin+Axis(i)*HandleLength));painter.Stroke();}
            painter.fillColor=Color.yellow;painter.BeginPath();painter.Arc(Screen(origin),6,0,360);painter.Fill();
        }
    }
    void OnDestroy(){foreach(var pick in pickMeshes)if(pick!=null)Destroy(pick);if(texture!=null){texture.Release();Destroy(texture);}if(bitmap!=null)Destroy(bitmap);if(mesh!=null)Destroy(mesh);if(material!=null)Destroy(material);Destroy(seaMesh);Destroy(seaMaterial);Destroy(skyMaterial);}
}
}
