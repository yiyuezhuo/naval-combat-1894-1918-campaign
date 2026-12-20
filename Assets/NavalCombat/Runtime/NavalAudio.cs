using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.Networking;
using System.Collections;

namespace NavalCombat.Unity
{

public sealed class NavalAudio : MonoBehaviour
{
    sealed class Voice
    {
        public AudioSource Source;
        public double Start,End;
        public float Gain;
        public bool Active,Envelope;
    }
    AudioSource music;
    NavalAudioConfig config;
    readonly List<Voice> voices=new();
    readonly Dictionary<string,double> torpedoLast=new();
    readonly Dictionary<AudioClip,float> clipPeaks=new();
    readonly NavalSoundscape soundscape=new();
    readonly System.Random random=new();
    BattleSession session;
    Camera view;
    NavalWorld world;
    bool viewActive,modal,muted,paused;
    float effectsVolume=.3f;
    [Serializable] sealed class Playlist { public string[] tracks; }
    string[] tracks;
    int track, failedTracks;
    AudioClip currentSong;
    UnityWebRequest songRequest;

    static AudioType MusicType(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".ogg" => AudioType.OGGVORBIS, ".mp3" => AudioType.MPEG, ".wav" => AudioType.WAV,
        _ => throw new InvalidDataException("Unsupported music format: " + name)
    };

    static string[] LoadPlaylist()
    {
        var files = ContentFiles.Current;
        return files.Read("Music/playlist.json", path =>
        {
            var list = JsonUtility.FromJson<Playlist>(File.ReadAllText(path));
            if (list?.tracks == null) throw new InvalidDataException("Missing tracks.");
            return list.tracks.Select(name =>
            {
                MusicType(name);
                string file = files.Resolve("Music/" + ContentFiles.Relative(name));
                if (!File.Exists(file)) throw new FileNotFoundException(file);
                return file;
            }).ToArray();
        });
    }

    IEnumerator LoadSong(string path)
    {
        if (currentSong) { music.clip = null; Destroy(currentSong); currentSong = null; }
        using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, MusicType(path));
        songRequest = request;
        try
        {
            ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = true;
            yield return request.SendWebRequest();
            if (request.result == UnityWebRequest.Result.Success)
                currentSong = DownloadHandlerAudioClip.GetContent(request);
            if (!currentSong)
            {
                Debug.LogWarning($"Cannot play {path}: {request.error}");
                failedTracks++;
                yield break;
            }
            music.clip = currentSong;
            failedTracks = 0;
            if (isActiveAndEnabled && MusicEnabled && session?.Phase == BattlePhase.Running) music.Play();
            else songReady = true;
        }
        finally { songRequest = null; }
    }
    bool songReady;
    public bool MusicEnabled {get;set;}
    public bool EffectsEnabled
    {
        get=>!muted;
        set {muted=!value;if(muted)StopEffects();}
    }
    public float MusicVolume {get=>music.volume;set=>music.volume=Mathf.Clamp01(value);}
    public float EffectsVolume
    {
        get=>effectsVolume;
        set {effectsVolume=Mathf.Clamp01(value);if(effectsVolume<=0)StopEffects();else UpdateVoiceVolumes(AudioSettings.dspTime);}
    }
    public int ActiveVoiceCount=>voices.Count(v=>v.Active&&v.End>AudioSettings.dspTime);
    bool CanPlay=>isActiveAndEnabled && EffectsEnabled && effectsVolume>0 && viewActive && !modal
        && session?.Phase==BattlePhase.Running && session.Speed!=SimulationSpeed.Paused && config!=null;

    void Awake()
    {
        music=gameObject.AddComponent<AudioSource>();music.volume=.14f;music.playOnAwake=false;
        config=Resources.Load<NavalAudioConfig>("Naval/Audio/CombatAudio");
        if(config==null){Debug.LogError("Missing Naval/Audio/CombatAudio configuration.");return;}
        foreach(var clip in config.NearCannons.Concat(config.FarCannons).Append(config.Torpedo).Append(config.LargeExplosion).Where(c=>c!=null).Distinct())
        {
            var samples=new float[clip.samples*clip.channels];float peak=1;
            if(clip.GetData(samples,0)){peak=0;foreach(float sample in samples)peak=Mathf.Max(peak,Mathf.Abs(sample));}
            clipPeaks[clip]=peak;
        }
        var pool=new GameObject("Combat audio voices");pool.transform.SetParent(transform,false);
        for(int i=0;i<Mathf.Clamp(config.MaximumVoices,1,10);i++)
        {
            var go=new GameObject($"Voice {i+1:00}");go.transform.SetParent(pool.transform,false);
            var source=go.AddComponent<AudioSource>();source.playOnAwake=false;source.spatialBlend=0;
            source.loop=false;source.pitch=1;source.outputAudioMixerGroup=config.EffectsGroup;
            voices.Add(new Voice{Source=source});
        }
    }
    public void SetPresentationState(bool active,bool hasModal,NavalWorld navalWorld)
    {
        viewActive=active;modal=hasModal;world=navalWorld;view=world?.ViewCamera;
        if(!CanPlay)StopEffects();
    }
    NavalWorld shotWorld;
    public void Attach(BattleSession battle,NavalWorld visualWorld)
    {
        Detach();StopEffects();session=battle;shotWorld=visualWorld;
        shotWorld.ShotsPresented+=Shots;shotWorld.TorpedoesPresented+=Torpedoes;session.Changed+=StateChanged;
        shotWorld.LargeExplosionPresented+=LargeExplosion;
    }
    void Detach()
    {
        if(session==null)return;
        shotWorld.ShotsPresented-=Shots;shotWorld.TorpedoesPresented-=Torpedoes;session.Changed-=StateChanged;
        shotWorld.LargeExplosionPresented-=LargeExplosion;
        session=null;
    }
    void StateChanged(){if(!CanPlay)StopEffects();}
    bool OnScreen(double latitude,double longitude)
    {
        if(view==null||world==null)return false;
        return InViewport(view.WorldToViewportPoint(world.Project(latitude,longitude)));
    }
    bool InViewport(Vector3 p)=>p.z>view.nearClipPlane&&p.x>=0&&p.x<=1&&p.y>=0&&p.y<=1;
    void LargeExplosion(Vector3 origin)
    {
        if(!CanPlay||view==null)return;
        var p=view.WorldToViewportPoint(origin);
        float pan=p.z>view.nearClipPlane?Mathf.Clamp((p.x-.5f)*1.3f,-.65f,.65f):0;
        Schedule(config.LargeExplosion,InViewport(p)?1:config.OffscreenGain,pan,false,AudioSettings.dspTime);
    }
    void Shots(IReadOnlyList<GunneryShotResolvedEvent> shots,SimulationSpeed speed)
    {
        if(!CanPlay||shots.Count==0)return;
        soundscape.Report(shots.Count,shots.Any(s=>OnScreen(s.ShooterLatitudeDeg,s.ShooterLongitudeDeg)),AudioSettings.dspTime);
    }
    void Torpedoes(IReadOnlyList<TorpedoLaunchedEvent> shots,SimulationSpeed speed)
    {
        if(!CanPlay)return;
        double now=AudioSettings.dspTime;
        foreach(var group in shots.GroupBy(s=>s.ShooterId))
        {
            if(torpedoLast.TryGetValue(group.Key,out var last)&&now-last<config.TorpedoCooldownSeconds)continue;
            torpedoLast[group.Key]=now;
            var shot=group.First();
            float gain=(OnScreen(shot.LatitudeDeg,shot.LongitudeDeg)?1:config.OffscreenGain)*(float)(.85+random.NextDouble()*.15);
            Schedule(config.Torpedo,gain,0,true,now);
        }
        foreach(var key in torpedoLast.Where(p=>now-p.Value>2).Select(p=>p.Key).ToArray())torpedoLast.Remove(key);
    }
    void Schedule(AudioClip clip,float gain,float pan,bool envelope,double now)
    {
        if(clip==null||clip.loadState!=AudioDataLoadState.Loaded)return;
        var voice=voices.FirstOrDefault(v=>!v.Active||v.End<=now);
        // A magazine or cargo blast takes priority over the oldest ordinary tail.
        if(voice==null && clip==config.LargeExplosion)
            foreach(var candidate in voices)
                if(candidate.Source.clip!=clip && (voice==null||candidate.End<voice.End))
                    voice=candidate;
        if(voice==null)return;
        voice.Source.Stop();voice.Source.clip=clip;voice.Source.panStereo=pan;voice.Source.pitch=1;
        voice.Start=now+Math.Max(.01,config.ScheduleLeadSeconds);voice.End=voice.Start+clip.length;
        voice.Gain=gain;voice.Envelope=envelope;voice.Active=true;
        UpdateVoiceVolumes(now);
        voice.Source.PlayScheduled(voice.Start);
    }
    void EmitCannon(int index,bool far,float gain,float pan)
    {
        var clips=far?config.FarCannons:config.NearCannons;
        if(index<clips.Length)Schedule(clips[index],gain,pan,false,AudioSettings.dspTime);
    }
    void UpdateVoiceVolumes(double now)
    {
        float sum=0;
        foreach(var voice in voices)
            if(voice.Active&&now<voice.End)
                sum+=clipPeaks.GetValueOrDefault(voice.Source.clip,1)*voice.Gain*effectsVolume*Mathf.Sqrt(1+Mathf.Abs(voice.Source.panStereo));
        // Leave headroom before the mixer's compressor attack can respond. All voices
        // share this gain, preserving their relative near/far and screen/offscreen mix.
        float headroom=config==null?1:Mathf.Min(1,config.MaximumInputPeak/Mathf.Max(.0001f,sum));
        foreach(var voice in voices)
        {
            if(!voice.Active)continue;
            if(now>=voice.End){voice.Source.Stop();voice.Active=false;continue;}
            float envelope=voice.Envelope?Mathf.Clamp01((float)((now-voice.Start)/.005))*Mathf.Clamp01((float)((voice.End-now)/.05)):1;
            voice.Source.volume=voice.Gain*effectsVolume*envelope*headroom;
        }
    }
    public void StopEffects()
    {
        soundscape.Reset();torpedoLast.Clear();
        foreach(var voice in voices){voice.Source.Stop();voice.Source.clip=null;voice.Active=false;}
    }
    void Update()
    {
        if(CanPlay){soundscape.Tick(AudioSettings.dspTime,config.OffscreenGain,EmitCannon);UpdateVoiceVolumes(AudioSettings.dspTime);}
        else if(voices.Any(v=>v.Active))StopEffects();
        bool playing=MusicEnabled&&session?.Phase==BattlePhase.Running;
        if(!playing){if(music.isPlaying){music.Pause();paused=true;}return;}
        if(paused){music.UnPause();paused=false;return;}
        if (music.isPlaying || songRequest != null) return;
        if (songReady) { songReady = false; music.Play(); return; }
        tracks ??= LoadPlaylist();
        if (failedTracks >= tracks.Length) return;
        StartCoroutine(LoadSong(tracks[track]));
        track = (track + 1) % tracks.Length;
    }
    void OnEnable()=>AudioSettings.OnAudioConfigurationChanged+=AudioConfigurationChanged;
    void AudioConfigurationChanged(bool deviceChanged)=>StopEffects();
    void OnDisable(){AudioSettings.OnAudioConfigurationChanged-=AudioConfigurationChanged;StopEffects();}
    void OnDestroy()
    {
        songRequest?.Abort();
        songRequest?.Dispose();
        if (currentSong) Destroy(currentSong);
        Detach();
        StopEffects();
    }
}
}
