using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace NavalCombat.Unity
{
// Both maps reserve a right click for orders. Once a drag starts, returning
// to the press position must not turn it back into a click.
public sealed class MapPointerDrag
{
    const float ClickTolerance=5;
    VisualElement view;
    int pointerId;
    Vector2 previous;
    bool pendingClick;
    public int Button { get; private set; }
    public bool Active=>view!=null;
    public bool Tracks(int id)=>Active && id==pointerId;

    public void Begin(VisualElement viewport,PointerDownEvent e)
    {
        view=viewport;
        pointerId=e.pointerId;
        Button=e.button;
        previous=e.position;
        pendingClick=Button==1;
        view.CapturePointer(pointerId);
        e.StopPropagation();
    }

    public bool Move(PointerMoveEvent e,out Vector2 delta)
    {
        delta=(Vector2)e.position-previous;
        if(!Tracks(e.pointerId))return false;
        if(!view.HasPointerCapture(pointerId)||(e.pressedButtons & (1<<Button))==0){Cancel();return false;}
        e.StopPropagation();
        if(pendingClick && delta.magnitude<ClickTolerance)return false;
        pendingClick=false;
        previous=e.position;
        return true;
    }

    public bool EndWithRightClick(PointerUpEvent e)
    {
        if(!Tracks(e.pointerId))return false;
        // Capture can change before PointerCaptureOutEvent reaches the old view.
        bool click=pendingClick && e.button==1 && view.HasPointerCapture(pointerId)
            && Vector2.Distance(previous,e.position)<ClickTolerance && view.worldBound.Contains(e.position);
        Cancel();
        e.StopPropagation();
        return click;
    }

    public void Cancel()
    {
        if(!Active)return;
        var viewport=view;
        view=null;
        if(viewport.HasPointerCapture(pointerId))viewport.ReleasePointer(pointerId);
    }
}

public sealed partial class NavalGame
{
    sealed class MapTouch
    {
        public Vector2 Start,Position;
        public float Began;
        public bool Moved,Blocked,Fired;
    }
    readonly Dictionary<int,MapTouch> mapTouches=new();
    readonly HashSet<int> activeTouchPointers=new();
    VisualElement mapInput;
    Vector2? mapHover;
    readonly MapPointerDrag mapDrag=new();
    bool pointMenuOnClick;
    bool RightDragEnabled=>World.OnDeck || RightDragPreference.Enabled;
    readonly KeyboardZoom keyboardZoom=new();
    void ZoomMap(float deltaY)=>World.Zoom(-deltaY*.2f);

    static int Pressed(KeyControl key)=>key.isPressed || key.wasPressedThisFrame ? 1 : 0;
    static Vector2 PanKeys(Keyboard keys)=>new(Pressed(keys.dKey)-Pressed(keys.aKey),Pressed(keys.wKey)-Pressed(keys.sKey));
    bool CanNavigateMap(Keyboard keys)=>(World.ViewMode is "3D" or "Chart") && !World.OnDeck && ViewKeys.CanRead(Replay == null ? mapInput : replayMap,keys);

    void ReadMapNavigation(Keyboard keys)
    {
        var direction=PanKeys(keys);
        int turn=Pressed(keys.eKey)-Pressed(keys.qKey);
        int tilt=World.ViewMode=="3D" ? Pressed(keys.gKey)-Pressed(keys.tKey) : 0;
        if((direction==Vector2.zero && turn==0 && tilt==0) || !CanNavigateMap(keys))return;
        World.NavigateMap(direction,turn,tilt,Mathf.Min(Time.unscaledDeltaTime,.1f));
    }

    void OnMapNavigation(NavigationMoveEvent e)
    {
        // UI/Navigate also binds WASD. Keep panning from moving focus or adjusting a ship's orders.
        if(CurrentScreen!="battle" || busy || modal || contextMenu!=null ||
           e.direction is NavigationMoveEvent.Direction.Next or NavigationMoveEvent.Direction.Previous)return;
        var keys=Keyboard.current;
        if(keys==null || PanKeys(keys)==Vector2.zero || !CanNavigateMap(keys))return;
        root.focusController.IgnoreEvent(e);
        e.StopPropagation();
    }

    const float LongPressSeconds=.5f,DragThresholdPanelUnits=12,TouchPickRadiusPanelUnits=24;
    Vector2 PanelToScreen(Vector2 point)
    {
        var zero=RuntimePanelUtils.ScreenToPanel(root.panel,Vector2.zero);
        var end=RuntimePanelUtils.ScreenToPanel(root.panel,new Vector2(Screen.width,Screen.height));
        return new Vector2((point.x-zero.x)/(end.x-zero.x)*Screen.width,Screen.height-(point.y-zero.y)/(end.y-zero.y)*Screen.height);
    }
    float TouchPickRadius(Vector2 panel)=>Vector2.Distance(PanelToScreen(panel),PanelToScreen(panel+Vector2.right*TouchPickRadiusPanelUnits));
    void MapSelect(Vector2 panel,bool touch=false)
    {
        if(World.OnDeck)return;
        var screen=PanelToScreen(panel);var radius=touch?TouchPickRadius(panel):0;
        var ship=World.Pick(screen,radius);
        if(ship==null)
        {
            var wreck=PickWreck(panel,touch);
            if(wreck!=null)Execute(()=>OpenShipState(wreck));
            return;
        }
        if(World.ViewMode=="Bridge")World.BridgeTargetId=ship.objectId;else Select(ship);
    }
    void MapContext(Vector2 panel,bool touch=false,bool pointMenu=false)=>Execute(()=>
    {
        if(World.OnDeck && touch)return;
        var screen=PanelToScreen(panel);
        var hit=World.Pick(screen,touch?TouchPickRadius(panel):0);
        if(hit==null && PickWreck(panel,touch)!=null){CloseContext();return;}
        if(pointMenu)
        {
            CloseContext();
            if(World.SeaPoint(screen,out var location))ShowPointMenu(location,root.WorldToLocal(panel));
            return;
        }
        if(hit!=null)ShowTacticalMenu(hit,root.WorldToLocal(panel));
        else{CloseContext();if(World.SeaPoint(screen,out var point))TryIssueMapCourse(point.LatDeg,point.LonDeg);}
    });
    void SetupMapInput()
    {
        mapInput=Q<VisualElement>("viewport");
        // Without a focused control, navigation targets the panel itself.
        var panelRoot=root.panel.visualTree;
        panelRoot.RegisterCallback<NavigationMoveEvent>(OnMapNavigation,TrickleDown.TrickleDown);
        root.RegisterCallback<DetachFromPanelEvent>(_=>panelRoot.UnregisterCallback<NavigationMoveEvent>(OnMapNavigation,TrickleDown.TrickleDown));
        mapInput.RegisterCallback<PointerLeaveEvent>(_=>mapHover=null);
        root.RegisterCallback<PointerDownEvent>(e=>
        {
            if(e.pointerType!=PointerType.touch)return;
            activeTouchPointers.Add(e.pointerId);
            if(activeTouchPointers.Count>1){foreach(var touch in mapTouches.Values)touch.Blocked=true;}
            root.AddToClassList("touch-input");
            var target=e.target as VisualElement;
            if(modal||target==null||(!mapInput.Contains(target)&&target!=mapInput)||IsHudTarget(target))CancelMapGestures();
        },TrickleDown.TrickleDown);
        root.RegisterCallback<PointerUpEvent>(e=>{activeTouchPointers.Remove(e.pointerId);},TrickleDown.TrickleDown);
        root.RegisterCallback<PointerCancelEvent>(e=>{activeTouchPointers.Remove(e.pointerId);CancelMapGestures();},TrickleDown.TrickleDown);
        mapInput.RegisterCallback<PointerDownEvent>(e=>
        {
            if(modal||busy||CurrentScreen!="battle"||IsHudTarget(e.target as VisualElement)){return;}
            Vector2 point=e.position;
            if(BeginRaidPointer(e))return;
            if(e.pointerType==PointerType.touch)
            {
                // Captured pointers can deliver another down without ending the gesture.
                // Keep its original start time, position and multi-touch suppression.
                if(mapTouches.ContainsKey(e.pointerId))
                {
                    e.StopPropagation();return;
                }
                activeTouchPointers.Add(e.pointerId);
                CloseContext();mapTouches[e.pointerId]=new MapTouch{Start=point,Position=point,Began=Time.unscaledTime};
                if(activeTouchPointers.Count>1)foreach(var t in mapTouches.Values)t.Blocked=true;
                mapInput.CapturePointer(e.pointerId);e.StopPropagation();return;
            }
            if(e.pointerType!=PointerType.mouse||mapDrag.Active)return;
            pointMenuOnClick=e.button==1 && (e.ctrlKey || Keyboard.current?.ctrlKey.isPressed==true);
            if(e.button==0 && !World.OnDeck)MapSelect(point);
            else if(e.button==1 && !RightDragEnabled){MapContext(point,pointMenu:pointMenuOnClick);e.StopPropagation();}
            else if(e.button is 0 or 1 or 2)mapDrag.Begin(mapInput,e);
        });
        mapInput.RegisterCallback<PointerMoveEvent>(e=>
        {
            if(e.pointerType==PointerType.mouse)mapHover=IsHudTarget(e.target as VisualElement)?null:(Vector2)e.position;
            if(modal||busy){CancelMapGestures();return;}
            if(MoveRaidPointer(e))return;
            if(e.pointerType==PointerType.touch)
            {
                if(!mapTouches.TryGetValue(e.pointerId,out var touch))return;
                Vector2 point=e.position,previous=touch.Position;
                if(mapTouches.Count==2)
                {
                    var other=mapTouches.First(p=>p.Key!=e.pointerId).Value;
                    float before=Vector2.Distance(previous,other.Position),after=Vector2.Distance(point,other.Position);
                    touch.Position=point;
                    if(before>10&&after>10)World.Zoom(Mathf.Log(after/before)/.12f);
                    var delta=(point-previous)*.5f;delta.y=-delta.y;
                    if(World.ViewMode=="3D")World.Orbit(delta);
                    else World.Pan(World.ViewMode=="Bridge"?-delta:delta);
                }
                else
                {
                    touch.Position=point;
                    if(touch.Blocked||touch.Fired||mapTouches.Count!=1)return;
                    if(Vector2.Distance(point,touch.Start)>DragThresholdPanelUnits)
                    {
                        touch.Moved=true;
                    }
                    if(touch.Moved){var delta=point-previous;delta.y=-delta.y;World.Pan(World.ViewMode=="Bridge"?-delta:delta);}
                }
                e.StopPropagation();return;
            }
            if(e.pointerType!=PointerType.mouse||!mapDrag.Move(e,out var mouseDelta))return;
            if(mapDrag.Button==0){World.TurnDeckCharacter(mouseDelta.x);return;}
            mouseDelta.y=-mouseDelta.y;
            if(World.ViewMode=="Bridge")World.Pan(-mouseDelta);
            else if(e.shiftKey||Keyboard.current?.shiftKey.isPressed==true)World.Orbit(mouseDelta);
            else World.Pan(mouseDelta);
        });
        mapInput.RegisterCallback<PointerUpEvent>(e=>
        {
            if(EndRaidPointer(e))return;
            // Captured up events do not always reach the root callback.
            // Remove here too; HashSet.Remove is safe if the root already handled it.
            if(e.pointerType==PointerType.touch)activeTouchPointers.Remove(e.pointerId);
            if(e.pointerType==PointerType.touch&&mapTouches.Remove(e.pointerId,out var touch))
            {
                if(!modal&&!busy&&!touch.Moved&&!touch.Blocked&&!touch.Fired)MapSelect(touch.Position,true);
                foreach(var remaining in mapTouches.Values)remaining.Blocked=true;
                e.StopPropagation();
            }
            else if(e.pointerType==PointerType.mouse)
            {
                Vector2 point=e.position;
                if(mapDrag.EndWithRightClick(e) && RightDragEnabled &&
                   !modal && !busy && CurrentScreen=="battle" && !IsHudTarget(root.panel.Pick(point)))
                    MapContext(point,pointMenu:pointMenuOnClick || e.ctrlKey);
                return;
            }
            mapInput.ReleasePointer(e.pointerId);
        });
        mapInput.RegisterCallback<PointerCancelEvent>(e=>{activeTouchPointers.Remove(e.pointerId);CancelMapGestures();});
        mapInput.RegisterCallback<PointerCaptureOutEvent>(e=>{if(raidPointer==e.pointerId || mapTouches.ContainsKey(e.pointerId))CancelMapGestures();else if(mapDrag.Tracks(e.pointerId))mapDrag.Cancel();});
        mapInput.RegisterCallback<WheelEvent>(e=>{if(modal||IsHudTarget(e.target as VisualElement))return;ZoomMap(e.delta.y);e.StopPropagation();});
    }
    void UpdateMapTouch()
    {
        if(modal||busy||CurrentScreen!="battle"){CancelMapGestures();return;}
        if(mapTouches.Count!=1)return;
        var touch=mapTouches.Values.First();
        if(!touch.Moved&&!touch.Blocked&&!touch.Fired&&Time.unscaledTime-touch.Began>=LongPressSeconds)
        {touch.Fired=true;MapContext(touch.Start,true);}
    }
    void CancelMapGestures()
    {
        CancelRaidEdit();
        mapDrag.Cancel();
        if(mapTouches.Count==0)return;
        var ids=mapTouches.Keys.ToArray();mapTouches.Clear();
        foreach(var id in ids){activeTouchPointers.Remove(id);mapInput?.ReleasePointer(id);}
    }
    void OnApplicationFocus(bool focused){if(!focused){CancelMapGestures();activeTouchPointers.Clear();}}
}
}
