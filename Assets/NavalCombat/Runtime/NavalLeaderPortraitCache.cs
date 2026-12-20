using System.Collections;
using System.IO;
using CoreUtils;
using UnityEngine;
using UnityEngine.Networking;

namespace NavalCombat.Unity
{
public sealed class NavalLeaderPortraitCache : MonoBehaviour
{
    public sealed class Entry
    {
        public bool Finished;
        public Texture2D Texture;
    }
    readonly Dictionary<string,Entry> entries=new();
    readonly HashSet<UnityWebRequest> requests=new();
    readonly Dictionary<(string dna,bool useSpyglass,bool captive),RenderTexture> cardModels=new();
    NavalLeaderStage cardStage;
    (string dna,bool useSpyglass,bool captive)? buildingCard;
    const int BattleModelLimit=10;
    internal const string LowQualityPreference="Naval.LowOfficerModelQuality";
    internal bool IsBattle { get; private set; }
    internal bool LowQuality { get; private set; }
    internal int ModelGeneration { get; private set; }

    sealed class BattleModel
    {
        public (string dna,bool spyglass) key;
        public NavalLeaderStage stage;
        public int viewers;
    }
    // Least recently used first. HUD, dossier and card capture can borrow the same stage.
    readonly List<BattleModel> models=new();

    void Awake()
    {
        IsBattle=TryGetComponent<NavalGame>(out _);
        LowQuality=IsBattle && PlayerPrefs.GetInt(LowQualityPreference,0)!=0;
    }

    internal void SetBattleQuality(bool low)
    {
        if(LowQuality==low)return;
        LowQuality=low;
        ClearCardModels();
    }

    internal NavalLeaderStage AcquireModel(string dna,bool spyglass)
    {
        var key=(dna,spyglass);
        var model=models.Find(m=>m.key==key);
        if(model!=null)models.Remove(model);
        else
        {
            if(models.Count>=BattleModelLimit)
            {
                var oldest=models.Find(m=>m.viewers==0);
                if(oldest!=null)RemoveModel(oldest);
            }
            var stage=new GameObject("Battle officer portrait").AddComponent<NavalLeaderStage>();
            stage.BattleAtlasScale=LowQuality?0.5f:1f;
            model=new BattleModel{key=key,stage=stage};
        }
        models.Add(model);
        model.viewers++;
        model.stage.Show(dna,spyglass);
        return model.stage;
    }

    internal void ReleaseModel(NavalLeaderStage stage)
    {
        var model=models.Find(m=>m.stage==stage);
        if(model==null || --model.viewers>0)return;
        model.stage.SetVisible(false);
        if((!stage.Ready && !stage.Failed) || models.Count>BattleModelLimit)RemoveModel(model);
    }

    void RemoveModel(BattleModel model)
    {
        models.Remove(model);
        if(model.stage==null)return;
        model.stage.SetVisible(false);
        Destroy(model.stage.gameObject);
    }

    public NavalPortraitMode Resolve(Leader leader,NavalPortraitMode mode,bool failedModel,out Entry photo)
    {
        photo=null;
        bool model=!failedModel && !string.IsNullOrWhiteSpace(leader?.umaAppearance);
        if(model && (mode is NavalPortraitMode.PreferModel or NavalPortraitMode.Model))return NavalPortraitMode.Model;
        if((mode is NavalPortraitMode.Photo or NavalPortraitMode.PreferPhoto or NavalPortraitMode.PreferModel)
            && !string.IsNullOrWhiteSpace(leader?.portraitReference?.path))
        {
            photo=Get(leader.portraitReference);
            if(!photo.Finished || photo.Texture!=null)return NavalPortraitMode.Photo;
        }
        return model && mode==NavalPortraitMode.PreferPhoto ? NavalPortraitMode.Model : NavalPortraitMode.Hidden;
    }

    public Texture CardImage(Leader leader,NavalPortraitMode mode,out bool loading,bool useSpyglass=false,bool captive=false)
    {
        var dna=leader.umaAppearance;
        RenderTexture frame=null;
        var key=(dna,useSpyglass,captive);
        bool cached=!string.IsNullOrWhiteSpace(dna) && cardModels.TryGetValue(key,out frame);
        var source=Resolve(leader,mode,cached && frame==null,out var photo);
        loading=source==NavalPortraitMode.Photo && !photo.Finished || source==NavalPortraitMode.Model && !cached;
        if(source==NavalPortraitMode.Photo)return photo.Texture;
        if(source!=NavalPortraitMode.Model)return null;
        if(cached)return frame;
        if(buildingCard==null)
        {
            buildingCard=key;
            if(IsBattle)cardStage=AcquireModel(dna,useSpyglass);
            else
            {
                if(cardStage==null)cardStage=new GameObject("Officer card portrait stage").AddComponent<NavalLeaderStage>();
                cardStage.Show(dna,useSpyglass,captive);
            }
        }
        return null;
    }

    void Update()
    {
        if(buildingCard==null || (!cardStage.Ready && !cardStage.Failed))return;
        RenderTexture frame=null;
        if(cardStage.Ready)
        {
            frame=new RenderTexture(192,240,0,RenderTextureFormat.ARGB32){name="Officer card portrait"};
            Graphics.Blit(cardStage.Texture,frame,new Vector2(.5f,.5f),new Vector2(.25f,.5f));
        }
        cardModels[buildingCard.Value]=frame;
        buildingCard=null;
        if(IsBattle){ReleaseModel(cardStage);cardStage=null;}
        else cardStage.SetVisible(false);
    }

    public void ClearCardModels()
    {
        buildingCard=null;
        if(IsBattle)
        {
            ModelGeneration++;
            while(models.Count>0)RemoveModel(models[models.Count-1]);
            cardStage=null;
        }
        else if(cardStage!=null){cardStage.SetVisible(false);Destroy(cardStage.gameObject);cardStage=null;}
        foreach(var frame in cardModels.Values)if(frame!=null){frame.Release();Destroy(frame);}
        cardModels.Clear();
    }

    public Entry Get(PictureReference reference,bool reload=false)
    {
        string path=reference.path.Replace('\\','/');
        string key=$"{reference.isBuiltin}|{path}";
        if(entries.TryGetValue(key,out var previous) && (!reload || !previous.Finished))return previous;
        var entry=new Entry();
        if(previous==null)entries.Add(key,entry);
        StartCoroutine(Load(path,reference.isBuiltin,entry,previous));
        return entry;
    }

    IEnumerator Load(string path,bool builtin,Entry entry,Entry previous)
    {
        string uri;
        try
        {
            if(builtin)path=ContentFiles.Current.Resolve("NavalCombat/"+path);
            uri=path.Contains("://")?path:new Uri(Path.GetFullPath(path)).AbsoluteUri;
        }
        catch(Exception ex) when (ex is ArgumentException or InvalidDataException){entry.Finished=true;yield break;}
        using(var request=UnityWebRequestTexture.GetTexture(uri))
        {
            requests.Add(request);
            yield return request.SendWebRequest();
            if(request.result==UnityWebRequest.Result.Success)entry.Texture=DownloadHandlerTexture.GetContent(request);
            // A reselected file may have changed on disk. Keep the old photo if decoding fails.
            if(previous!=null && entry.Texture!=null)
            {
                if(previous.Texture!=null)Destroy(previous.Texture);
                previous.Texture=entry.Texture;
            }
            entry.Finished=true;
            requests.Remove(request);
        }
    }

    void OnDestroy()
    {
        ClearCardModels();
        foreach(var request in requests){request.Abort();request.Dispose();}
        requests.Clear();
        foreach(var entry in entries.Values)if(entry.Texture!=null)Destroy(entry.Texture);
        entries.Clear();
    }
}
}
