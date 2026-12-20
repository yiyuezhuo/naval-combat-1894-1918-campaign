using System;
using System.IO;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.Networking;

namespace Campaign3
{
    internal enum CampaignCue
    {
        Button, SelectNavy, SelectArmy, MoveOrder, LandBattle, DeclareWar, WarDeclared,
        Landing, EnemyLanding, NavalBattle, LandVictory, LandDefeat
    }

    internal sealed class CampaignAudio : MonoBehaviour
    {
        const string MusicKey = "Campaign.MusicVolume", EffectsKey = "Campaign.EffectsVolume";
        AudioClip[] clips;
        double[] nextAllowed;
        AudioSource effects, music;
        int clickFrame = -1, lastActionFrame = -1;
        NationalState state;

        [Serializable] sealed class Playlist { public Track[] tracks; }
        [Serializable] sealed class Track { public string file; public float gain_db; }
        readonly System.Random shuffle = new();
        Track[] tracks;
        Track last;
        int next, failures;
        UnityWebRequest request;
        float musicVolume, gain = 1;

        internal float MusicVolume
        {
            get => musicVolume;
            set
            {
                musicVolume = Mathf.Clamp01(value);
                music.volume = musicVolume * gain;
                PlayerPrefs.SetFloat(MusicKey, musicVolume);
            }
        }

        internal float EffectsVolume
        {
            get => effects.volume;
            set
            {
                effects.volume = Mathf.Clamp01(value);
                PlayerPrefs.SetFloat(EffectsKey, effects.volume);
            }
        }

        void Awake()
        {
            if (!FindAnyObjectByType<AudioListener>()) gameObject.AddComponent<AudioListener>();
            effects = gameObject.AddComponent<AudioSource>();
            music = gameObject.AddComponent<AudioSource>();
            effects.playOnAwake = music.playOnAwake = false;
            effects.volume = PlayerPrefs.GetFloat(EffectsKey, .45f);
            musicVolume = PlayerPrefs.GetFloat(MusicKey, .55f);
            var cues = (CampaignCue[])Enum.GetValues(typeof(CampaignCue));
            clips = new AudioClip[cues.Length];
            nextAllowed = new double[cues.Length];
            foreach (var cue in cues)
                clips[(int)cue] = Resources.Load<AudioClip>("Campaign3/Audio/" + cue);

            try
            {
                tracks = ContentFiles.Current.Read("Music/campaign.json", path =>
                    JsonUtility.FromJson<Playlist>(File.ReadAllText(path))?.tracks
                    ?? throw new InvalidDataException("Missing campaign tracks."));
                next = tracks.Length;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Cannot load campaign music: " + e.Message);
                tracks = Array.Empty<Track>();
            }
        }

        internal void Bind(NationalState world)
        {
            if (state != null)
            {
                state.WarDeclared -= OnDeclaration;
                state.LandingStarted -= OnLanding;
            }
            state = world;
            if (state == null) return;
            state.WarDeclared += OnDeclaration;
            state.LandingStarted += OnLanding;
        }

        void OnDeclaration(int attacker, int defender)
        {
            if (attacker == state.Player) Play(CampaignCue.DeclareWar);
            else if (defender == state.Player) Play(CampaignCue.WarDeclared);
        }

        void OnLanding(int attacker, int defender)
        {
            if (attacker == state.Player) Play(CampaignCue.Landing);
            else if (defender == state.Player) Play(CampaignCue.EnemyLanding);
        }

        // UI Toolkit can dispatch after LateUpdate. Compare both callbacks' original frames.
        internal void Click() => clickFrame = Time.frameCount;

        internal void Play(CampaignCue cue)
        {
            if (cue != CampaignCue.Button) lastActionFrame = Time.frameCount;
            int i = (int)cue;
            double now = AudioSettings.dspTime;
            if (now < nextAllowed[i] || effects.volume <= 0 || !clips[i]) return;
            nextAllowed[i] = now + (cue is CampaignCue.Landing or CampaignCue.EnemyLanding ? .8 : .06);
            effects.PlayOneShot(clips[i]);
        }

        void LateUpdate()
        {
            if (clickFrame > lastActionFrame) Play(CampaignCue.Button);
            clickFrame = -1;
            if (request != null)
            {
                if (request.isDone) FinishLoad();
                return;
            }
            if (musicVolume > 0 && !music.isPlaying && failures < tracks.Length) StartTrack();
        }

        // One pass through the whole list, independent of the campaign simulation's random seed.
        Track TakeTrack()
        {
            if (next == tracks.Length)
            {
                for (int i = tracks.Length - 1; i > 0; --i)
                {
                    int j = shuffle.Next(i + 1);
                    (tracks[i], tracks[j]) = (tracks[j], tracks[i]);
                }
                if (tracks.Length > 1 && tracks[0] == last)
                    (tracks[0], tracks[1]) = (tracks[1], tracks[0]);
                next = 0;
            }
            return last = tracks[next++];
        }

        void StartTrack()
        {
            Skip();
            var track = TakeTrack();
            try
            {
                string path = ContentFiles.Current.Resolve("Music/" + ContentFiles.Relative(track.file));
                var type = Path.GetExtension(path).ToLowerInvariant() switch
                {
                    ".ogg" => AudioType.OGGVORBIS, ".mp3" => AudioType.MPEG, ".wav" => AudioType.WAV,
                    _ => throw new InvalidDataException("Unsupported music format: " + path)
                };
                if (!File.Exists(path)) throw new FileNotFoundException(path);
                gain = Mathf.Pow(10, track.gain_db / 20);
                request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
                ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = true;
                request.SendWebRequest();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Cannot load campaign track: " + e.Message);
                failures++;
                Skip();
            }
        }

        void FinishLoad()
        {
            using var loaded = request;
            request = null;
            var clip = loaded.result == UnityWebRequest.Result.Success
                ? DownloadHandlerAudioClip.GetContent(loaded) : null;
            if (!clip)
            {
                Debug.LogWarning($"Cannot play {loaded.url}: {loaded.error}");
                failures++;
                return;
            }
            failures = 0;
            clip.name = last.file;
            music.clip = clip;
            music.volume = musicVolume * gain;
            music.Play();
        }

        internal void Skip()
        {
            request?.Abort();
            request?.Dispose();
            request = null;
            if (!music || !music.clip) return;
            music.Stop();
            Destroy(music.clip);
            music.clip = null;
        }

        void OnDestroy()
        {
            Bind(null);
            Skip();
        }
    }
}
