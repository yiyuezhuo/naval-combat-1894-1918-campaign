using CoreUtils;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public enum NavalPortraitMode { PreferModel, Photo, Model, PreferPhoto, Hidden }

public sealed class NavalLeaderPortraitView : IDisposable
{
    readonly NavalPortraitPreferences preferences;
    NavalPortraitMode SelectedMode => preferences.Mode;

    public VisualElement Root { get; } = new();
    public DropdownField Mode { get; }
    public bool HasImage { get; private set; }
    public bool ReserveSpace { get; private set; }
    public event Action<Leader> DisplayedLeaderChanged;
    readonly NavalLeaderPortraitCache cache;
    readonly Image image;
    readonly bool topAlignedPhotos;
    readonly bool captive;
    readonly VisualElement caption, navigation;
    readonly Label name, position;
    readonly IVisualElementScheduledItem refresh;
    NavalLeaderStage stage;
    RenderTexture heldFrame;
    Leader leader;
    Leader displayedLeader;
    string role,requestedAppearance;
    bool useSpyglass,requestedSpyglass;
    bool failedBattleModel;
    int modelGeneration;
    bool disposed, suspended;
    bool inspection;
    float inspectionYaw, inspectionZoom=1;
    public void SetInspectionView(float yaw,float zoom)
    {
        inspection=true;inspectionYaw=yaw;inspectionZoom=zoom;
        stage?.SetInspectionView(yaw,zoom);
    }

    public NavalLeaderPortraitView(MonoBehaviour host,NavalPortraitPreferences preferences,Action previous,Action next,bool topAlignedPhotos=false,bool captive=false)
    {
        this.preferences=preferences;
        this.topAlignedPhotos=topAlignedPhotos;
        this.captive=captive;
        cache=host.GetComponent<NavalLeaderPortraitCache>()??host.gameObject.AddComponent<NavalLeaderPortraitCache>();
        Root.AddToClassList("leader-portrait");
        image=new Image{scaleMode=ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore};image.AddToClassList("leader-image");Root.Add(image);
        caption=new VisualElement{pickingMode=PickingMode.Ignore};caption.AddToClassList("leader-caption");Root.Add(caption);
        position=new Label();position.AddToClassList("leader-position");caption.Add(position);
        name=new Label();name.AddToClassList("leader-name");caption.Add(name);
        navigation=new VisualElement();navigation.AddToClassList("leader-navigation");Root.Add(navigation);
        navigation.Add(new Button(()=>previous?.Invoke()){text="‹",name="previousLeader"});
        navigation.Add(new Button(()=>next?.Invoke()){text="›",name="nextLeader"});
        Mode=preferences.CreateField("portraitMode", labelKey:null);Mode.AddToClassList("leader-mode");Root.Add(Mode);
        void RefreshMode() { if (!disposed) { HideStage(); Commit(null); RefreshImage(); } }
        Root.RegisterCallback<AttachToPanelEvent>(_=>preferences.Changed+=RefreshMode);
        Root.RegisterCallback<DetachFromPanelEvent>(_=>preferences.Changed-=RefreshMode);
        Root.RegisterCallback<DetachFromPanelEvent>(_=>HideStage());
        refresh=Root.schedule.Execute(RefreshImage).Every(100);
    }

    public void Localize(string previous,string next)
    {
        navigation.Q<Button>("previousLeader").tooltip=previous;
        navigation.Q<Button>("nextLeader").tooltip=next;
    }

    public void SetLeader(Leader value,string role,bool canSwitch,bool useSpyglass=false)
    {
        if(disposed)return;
        leader=value;
        this.useSpyglass=useSpyglass;
        this.role=role??"";
        navigation.style.display=canSwitch?DisplayStyle.Flex:DisplayStyle.None;
        RefreshImage();
    }

    public void SetSuspended(bool value)
    {
        suspended=value;
        if(value)HideStage();
    }

    void HoldFrame()
    {
        if(stage==null || image.image!=stage.Texture)return;
        if(heldFrame==null){heldFrame=new RenderTexture(stage.Texture.descriptor);heldFrame.Create();}
        Graphics.Blit(stage.Texture,heldFrame);
        image.image=heldFrame;
    }

    void HideStage()
    {
        if(stage==null)return;
        if(cache!=null && cache.IsBattle)
        {
            HoldFrame();
            failedBattleModel=stage.Failed;
            cache.ReleaseModel(stage);
            stage=null;
        }
        else stage.SetVisible(false);
    }

    void RefreshImage()
    {
        if(disposed)return;
        if(modelGeneration!=cache.ModelGeneration)
        {
            modelGeneration=cache.ModelGeneration;
            stage=null;
            failedBattleModel=false;
        }
        bool same=requestedAppearance==leader?.umaAppearance && requestedSpyglass==useSpyglass;
        bool failedModel=same && (failedBattleModel || (stage!=null && stage.Failed));
        var source=cache.Resolve(leader,SelectedMode,failedModel,out var photo);
        if(source==NavalPortraitMode.Hidden){HideStage();Commit(null);return;}
        ReserveSpace=true;
        Root.EnableInClassList("leader-collapsed",false);
        if(source==NavalPortraitMode.Photo)
        {
            HideStage();
            if(photo.Finished)Commit(photo.Texture);
        }
        else if(!suspended&&Root.panel!=null)
        {
            if(cache.IsBattle)
            {
                if(!same)HideStage();
                if(stage==null)
                {
                    stage=cache.AcquireModel(leader.umaAppearance,useSpyglass);
                    failedBattleModel=false;
                }
            }
            else if(stage==null)
            {
                stage=new GameObject("Commander portrait stage").AddComponent<NavalLeaderStage>();
                if(inspection)stage.SetInspectionView(inspectionYaw,inspectionZoom);
            }
            if(!same)
            {
                if(!cache.IsBattle)HoldFrame();
                requestedAppearance=leader.umaAppearance;
                requestedSpyglass=useSpyglass;
            }
            if(!cache.IsBattle)stage.Show(requestedAppearance,useSpyglass,captive);
            if(stage.Ready)Commit(stage.Texture);
            else if(stage.Failed && SelectedMode==NavalPortraitMode.Model)Commit(null);
        }
    }

    void Commit(Texture texture)
    {
        var backgroundPhoto=topAlignedPhotos?texture as Texture2D:null;
        image.style.backgroundImage=backgroundPhoto!=null?new StyleBackground(backgroundPhoto):StyleKeyword.None;
        image.image=backgroundPhoto!=null?null:texture;
        image.scaleMode=image.image is Texture2D?ScaleMode.ScaleAndCrop:ScaleMode.ScaleToFit;
        image.EnableInClassList("leader-model",texture is RenderTexture);
        HasImage=texture!=null;
        ReserveSpace=leader!=null && SelectedMode!=NavalPortraitMode.Hidden;
        name.text=leader?.name?.GetMergedName()??"";
        position.text=role;
        Root.tooltip=position.text+"\n"+name.text;
        image.style.display=HasImage?DisplayStyle.Flex:DisplayStyle.None;
        caption.style.display=ReserveSpace?DisplayStyle.Flex:DisplayStyle.None;
        Root.EnableInClassList("leader-collapsed",!ReserveSpace);
        if(displayedLeader!=leader){displayedLeader=leader;DisplayedLeaderChanged?.Invoke(leader);}
    }

    public void Dispose()
    {
        if(disposed)return;
        disposed=true;refresh.Pause();image.image=null;
        if(heldFrame!=null){heldFrame.Release();UnityEngine.Object.Destroy(heldFrame);}
        if(stage!=null)
        {
            if(cache!=null && cache.IsBattle)cache.ReleaseModel(stage);
            else UnityEngine.Object.Destroy(stage.gameObject);
            stage=null;
        }
    }
}
}
