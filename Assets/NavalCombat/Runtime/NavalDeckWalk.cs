using CharacterAnimations;
using CoreUtils;
using NavalCombat.Application;
using NavalCombat.Avalonia.Controls;
using NavalCombatCore;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;

namespace NavalCombat.Unity;

internal enum DeckIdle { Default, ObserveBinoculars, ObserveSpyglass, HoldBinoculars, HoldSpyglass }

public sealed partial class NavalWorld
{
    DeckWalker walker;
    internal bool OnDeck => walker != null;
    internal bool OnMainBridge => walker?.MainBridge == true;
    internal event Action<bool> DeckWalkEnded;
    internal Vector2 DeckInput { set { if (walker!=null) walker.Input=value; } }
    internal void SelectDeckIdle(DeckIdle idle) => walker?.SelectIdle(idle);
    internal void TurnDeckCharacter(float deltaX) => walker?.Turn(deltaX);

    internal bool CanWalkDeck(ShipLog ship) => ViewMode=="Bridge" && Session?.Phase==BattlePhase.Running
        && ship?.objectId==BridgeObserverId && ship?.IsOnMap()==true && !ship.IsLandBattery() && Session.CanInspect(ship);

    (NavalWalkDeck deck,Vector2 spawn,Transform model) DeckLocation(ShipLog ship,bool mainBridge)
    {
        if (!CanWalkDeck(ship) || !shipViews.TryGetValue(ship,out var view) || !view.Model || !view.Model.gameObject.activeInHierarchy)
            throw new InvalidOperationException(NavalText.Instance.Text("Ui.Deck.Unavailable"));
        var (length,beam)=NavalShipMesh.Dimensions(ship.shipClass);
        var deck=new NavalWalkDeck(view.Geometry,length,beam,mainBridge);
        var eye=NavalShipMesh.BridgeEye(ship.shipClass);
        if (!deck.TrySpawn(new Vector2(eye.X,eye.Y),out var spawn))
            throw new InvalidOperationException(NavalText.Instance.Text(mainBridge?"Ui.Deck.NoBridgeSpace":"Ui.Deck.NoSpace"));
        return (deck,spawn,view.Model);
    }

    internal void SwitchWalkDeck(ShipLog ship,bool mainBridge)
    {
        var location=DeckLocation(ship,mainBridge);
        walker.Place(location.deck,location.spawn,mainBridge);
    }

    internal void BeginDeckWalk(ShipLog ship, IReadOnlyList<Leader> party, bool mainBridge)
    {
        var (deck,spawn,model)=DeckLocation(ship,mainBridge);
        if (party.Count==0) throw new InvalidOperationException(NavalText.Instance.Text("Ui.Deck.NoOfficer"));
        EndDeckWalk();
        var group=new GameObject("Deck party");
        try
        {
            group.transform.SetParent(model,false);
            walker=new DeckWalker(group,deck,spawn,mainBridge,party,ViewCamera.fieldOfView);
        }
        catch
        {
            group.SetActive(false);
            Destroy(group);
            throw;
        }
    }

    internal void EndDeckWalk(bool failed=false)
    {
        if (walker==null) return;
        if (ViewCamera) ViewCamera.fieldOfView=walker.BridgeFov;
        walker.Dispose();
        walker=null;
        DeckWalkEnded?.Invoke(failed);
    }

    sealed class DeckFigure
    {
        internal readonly Transform Body;
        readonly Leader person;
        readonly AnimationClip idle,run;
        DynamicCharacterAvatar avatar;
        CharacterClipPlayer player;
        NavalSpyglassPose optics;
        RuntimeAnimatorController opticsController;
        DeckIdle selectedIdle;
        float started;
        bool running;
        internal bool Ready { get; private set; }
        internal bool TimedOut => avatar && !Ready && Time.realtimeSinceStartup-started>30;

        internal DeckFigure(Transform group,Leader person,AnimationClip idle,AnimationClip run,bool primary)
        {
            this.person=person;
            this.idle=idle;
            this.run=run;
            Body=new GameObject(primary?"Deck walker":"Deck follower - "+person.name.GetMergedName()).transform;
            Body.SetParent(group,false);
        }

        internal void Build()
        {
            var definition=AvatarDefinition.FromCompressedString(person.umaAppearance.Trim());
            if (string.IsNullOrEmpty(definition.RaceName) || !UMAAssetIndexer.Instance.GetRace(definition.RaceName))
                throw new InvalidOperationException(NavalText.Instance.Text("Ui.Deck.AppearanceError"));
            started=Time.realtimeSinceStartup;
            avatar=Body.gameObject.AddComponent<DynamicCharacterAvatar>();
            player=CharacterClipPlayer.Attach(avatar);
            avatar.CharacterUpdated.AddListener(Built);
            player.Play(idle,footIK:true);
            avatar.LoadAvatarDefinition(definition);
        }

        void Built(UMAData data)
        {
            if (data.cancelled) return;
            Ready=true;
            if (!running && selectedIdle!=DeckIdle.Default) ApplyAnimation();
        }

        internal void SelectIdle(DeckIdle value)
        {
            if (selectedIdle==value) return;
            selectedIdle=value;
            if (Ready && !running) ApplyAnimation();
        }

        void ApplyAnimation()
        {
            if (running || selectedIdle==DeckIdle.Default)
            {
                if (optics) optics.enabled=false;
                player.Play(running?run:idle,footIK:true);
                return;
            }
            var animator=avatar.animator;
            if (!opticsController) opticsController=Resources.Load<RuntimeAnimatorController>("Naval/LeaderIdle");
            animator.runtimeAnimatorController=opticsController;
            if (!optics) optics=animator.gameObject.AddComponent<NavalSpyglassPose>();
            optics.enabled=true;
            optics.Bind(animator,selectedIdle is DeckIdle.ObserveSpyglass or DeckIdle.HoldSpyglass,
                selectedIdle is DeckIdle.ObserveBinoculars or DeckIdle.ObserveSpyglass);
        }

        internal void Position(Vector2 point,float height,bool animate)
        {
            var next=new Vector3(point.x,height,point.y);
            var delta=next-Body.localPosition;
            bool moving=animate && delta.sqrMagnitude>1e-9f;
            Body.localPosition=next;
            if (moving) Body.localRotation=Quaternion.LookRotation(delta);
            if (Ready && moving!=running)
            {
                running=moving;
                ApplyAnimation();
            }
        }
        internal void Detach() { if (avatar) avatar.CharacterUpdated.RemoveListener(Built); }
    }

    sealed class DeckWalker
    {
        const float RunSpeed=3.6f, Spacing=.95f, SampleSize=.08f;
        readonly GameObject group;
        readonly Transform model;
        readonly DeckFigure[] figures;
        readonly Light light;
        readonly List<Vector2> trail=new();
        readonly Action<Vector2> record;
        int building;
        bool followersMoving;
        NavalWalkDeck deck;
        Vector2 position;
        internal readonly float BridgeFov;
        internal Vector2 Input;
        internal float Yaw, Pitch=14, Distance=3.2f;
        internal bool MainBridge { get; private set; }
        internal bool Valid => group && model && model.gameObject.activeInHierarchy;
        internal bool TimedOut => figures[0].TimedOut;
        internal void SelectIdle(DeckIdle idle) => figures[0].SelectIdle(idle);
        internal void Turn(float deltaX) => figures[0].Body.Rotate(0,-deltaX*.5f,0);

        internal DeckWalker(GameObject group,NavalWalkDeck deck,Vector2 spawn,bool mainBridge,IReadOnlyList<Leader> party,float fov)
        {
            this.group=group;
            model=group.transform.parent;
            BridgeFov=fov;
            var clips=CharacterClipSettings.Load();
            figures=party.Select((p,i)=>new DeckFigure(group.transform,p,clips.UmaIdle,clips.UmaRun,i==0)).ToArray();
            record=figures.Length>1 ? Record : null;
            var lamp=new GameObject("Deck figure light");
            lamp.transform.SetParent(group.transform,false);
            light=lamp.AddComponent<Light>();
            light.type=LightType.Point;
            light.range=7;
            light.shadows=LightShadows.None;
            light.intensity=0;
            Place(deck,spawn,mainBridge);
            figures[0].Build();
        }

        internal void Place(NavalWalkDeck surface,Vector2 spawn,bool mainBridge)
        {
            deck=surface;
            position=spawn;
            MainBridge=mainBridge;
            Input=Vector2.zero;
            followersMoving=false;
            float best=-1;
            for (int heading=0;heading<360;heading+=45)
            {
                var forward=Quaternion.Euler(0,heading,0)*Vector3.forward;
                var direction=new Vector2(forward.x,forward.z);
                float clearance=0;
                while (clearance<5 && deck.CanStand(spawn+direction*(clearance+.25f))) clearance+=.25f;
                float score=clearance+deck.CameraDistance(new Vector3(spawn.x,deck.Height+1.45f,spawn.y),-forward,Distance);
                if (score>best) { best=score; Yaw=heading; }
            }
            figures[0].Position(spawn,deck.Height,false);
            foreach (var figure in figures) figure.Body.localRotation=Quaternion.Euler(0,Yaw,0);
            trail.Clear();
            if (figures.Length==1) return;

            // Lay out a connected starting line, turning into a free passage on narrow platforms.
            trail.Add(spawn);
            float bearing=Yaw+180;
            const float stride=.25f;
            int steps=Mathf.CeilToInt((figures.Length-1)*Spacing/stride);
            for (int i=0;i<steps;i++)
            {
                bool advanced=false;
                for (int j=0;j<8;j++)
                {
                    float turn=((j+1)/2)*(j%2==0?-45:45);
                    var d=Quaternion.Euler(0,bearing+turn,0)*Vector3.forward;
                    var delta=new Vector2(d.x,d.z)*stride;
                    var next=trail[^1]+delta;
                    if ((deck.Move(trail[^1],delta)-next).sqrMagnitude>.00001f ||
                        trail.Any(p=>(next-p).sqrMagnitude<.22f*.22f)) continue;
                    trail.Add(next);
                    bearing+=turn;
                    advanced=true;
                    break;
                }
                if (!advanced) break;
            }
            trail.Reverse();
            trail.Add(spawn);
            FollowTrail(false);
        }

        // Keep only the travelled route needed by the last officer. The final point
        // follows the player between samples so small frame deltas don't grow the list.
        void Record(Vector2 next)
        {
            trail[^1]=next;
            if ((next-trail[^2]).sqrMagnitude>=SampleSize*SampleSize) trail.Add(next);
        }

        void FollowTrail(bool animate)
        {
            int cursor=trail.Count-1;
            var point=position;
            for (int i=1;i<figures.Length;i++)
            {
                float remaining=Spacing;
                while (remaining>0 && cursor>0)
                {
                    var previous=trail[cursor-1];
                    float length=Vector2.Distance(point,previous);
                    if (length>remaining)
                    {
                        var target=Vector2.MoveTowards(point,previous,remaining);
                        point=deck.CanStand(target)?target:previous;
                        break;
                    }
                    point=previous;
                    remaining-=length;
                    cursor--;
                }
                figures[i].Position(point,deck.Height,animate);
            }
            if (cursor>1) trail.RemoveRange(0,cursor-1);
        }

        void LoadNextFollower()
        {
            if (building>=figures.Length) return;
            var current=figures[building];
            if (!current.Ready && current.Body.gameObject.activeSelf)
            {
                if (!current.TimedOut) return;
                current.Detach();
                current.Body.gameObject.SetActive(false);
            }
            if (++building>=figures.Length) return;
            var next=figures[building];
            try { next.Build(); }
            catch(Exception ex)
            {
                next.Detach();
                next.Body.gameObject.SetActive(false);
                Debug.LogWarning(next.Body.name+": "+ex.Message);
            }
        }

        internal void Illuminate(Vector3 direction,Color color)
        {
            if (!light) return;
            light.transform.position=figures[0].Body.position+Vector3.up+direction*2.5f;
            light.color=color;
            light.intensity=4;
        }

        internal void Tick(Camera camera)
        {
            if (!figures[0].Ready) return;
            LoadNextFollower();
            var direction=Quaternion.Euler(0,Yaw,0)*new Vector3(Input.x,0,Input.y);
            var before=position;
            if (Input!=Vector2.zero)
                position=deck.Move(position,new Vector2(direction.x,direction.z)*(RunSpeed*Mathf.Min(Time.unscaledDeltaTime,.1f)),record);
            figures[0].Position(position,deck.Height,true);
            bool moved=before!=position;
            if (figures.Length>1 && (moved || followersMoving)) FollowTrail(true);
            followersMoving=moved;
            bool inCompany=figures.Length>1;
            var pivot=new Vector3(position.x,deck.Height+(inCompany?1.75f:1.45f),position.y);
            var orbit=Quaternion.Euler(Pitch,Yaw,0);
            // Offset the camera from the file of runners while keeping the leader in view.
            var boom=orbit*new Vector3(inCompany?Distance*.43f:0,0,-Distance);
            var back=boom.normalized;
            var offset=back*deck.CameraDistance(pivot,back,boom.magnitude);
            camera.fieldOfView=58;
            camera.transform.SetPositionAndRotation(model.TransformPoint(pivot+offset),model.rotation*Quaternion.LookRotation(-back));
        }

        internal void Dispose()
        {
            if (!group) return;
            foreach (var figure in figures) figure.Detach();
            group.SetActive(false);
            UnityEngine.Object.Destroy(group);
        }
    }
}
