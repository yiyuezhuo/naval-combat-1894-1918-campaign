using System;
using System.IO;
using NavalCombat.Application;
using UnityEngine;
using UnityEngine.Networking;

namespace NavalCombat.Unity
{
    // The two streams and their shuffle order live for the game session, independently of saves.
    public sealed class GameMusic : MonoBehaviour
    {
        const float FadeSeconds = 2f;
        static GameMusic instance;
        NavalGame naval;
        BattleSession battle;
        Channel strategy, tactical;

        public static Channel Strategy => instance.strategy;
        public static Channel Tactical => instance.tactical;

        public static void EnterStrategy() => Enter(null);

        internal static void Enter(NavalGame scene)
        {
            if (!instance)
            {
                var player = new GameObject("Game music", typeof(AudioListener));
                DontDestroyOnLoad(player);
                instance = player.AddComponent<GameMusic>();
                instance.strategy = new Channel(player, "Campaign", .55f, ReadStrategy);
                instance.tactical = new Channel(player, "Naval", .14f, ReadTactical);
            }
            instance.naval = scene;
        }

        void LateUpdate()
        {
            var running = naval && naval.Session?.Phase == BattlePhase.Running ? naval.Session : null;
            // A new sortie takes the next song. A paused simulation stays in the same sortie.
            if (running != null && battle != running) tactical.Skip();
            battle = running;
            float step = Mathf.Min(.1f, Time.unscaledDeltaTime) / FadeSeconds;
            strategy.Tick(!naval, step, keepPosition: true);
            tactical.Tick(running != null, step, keepPosition: running != null);
        }

        void OnDestroy()
        {
            strategy?.Skip();
            tactical?.Skip();
            if (instance == this) instance = null;
        }

        [Serializable] internal sealed class Track { public string file; public float gain_db; }
        [Serializable] sealed class CampaignList { public Track[] tracks; }
        [Serializable] sealed class BattleList { public string[] tracks; public float[] gain_db; }

        static Track[] ReadStrategy() => ContentFiles.Current.Read("Music/campaign.json", path =>
            JsonUtility.FromJson<CampaignList>(File.ReadAllText(path))?.tracks
                ?? throw new InvalidDataException("Missing campaign tracks."));

        // Keep accepting the filename-only playlists used by existing content packs.
        static Track[] ReadTactical() => ContentFiles.Current.Read("Music/playlist.json", path =>
        {
            var list = JsonUtility.FromJson<BattleList>(File.ReadAllText(path));
            if (list?.tracks == null) throw new InvalidDataException("Missing battle tracks.");
            var result = new Track[list.tracks.Length];
            for (int i = 0; i < result.Length; i++)
            {
                string file = list.tracks[i];
                Format(file);
                if (!File.Exists(Resolve(file))) throw new FileNotFoundException(file);
                result[i] = new Track { file = file, gain_db = list.gain_db?.Length == result.Length ? list.gain_db[i] : 0 };
            }
            return result;
        });

        static string Resolve(string file) => ContentFiles.Current.Resolve("Music/" + ContentFiles.Relative(file));
        static AudioType Format(string file) => Path.GetExtension(file)?.ToLowerInvariant() switch
        {
            ".ogg" => AudioType.OGGVORBIS, ".mp3" => AudioType.MPEG, ".wav" => AudioType.WAV,
            _ => throw new InvalidDataException("Unsupported music format: " + file)
        };

        public sealed class Channel
        {
            readonly string prefix;
            readonly AudioSource source;
            readonly System.Random shuffle = new();
            readonly Track[] tracks;
            Track last;
            int next, failures;
            UnityWebRequest request;
            bool enabled, paused;
            float volume, fade, gain;

            internal Channel(GameObject owner, string prefix, float defaultVolume, Func<Track[]> load)
            {
                this.prefix = prefix;
                source = owner.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.volume = 0;
                volume = Mathf.Clamp01(PlayerPrefs.GetFloat(prefix + ".MusicVolume", defaultVolume));
                enabled = PlayerPrefs.GetInt(prefix + ".MusicEnabled", 1) != 0;
                try { tracks = load(); }
                catch (Exception e)
                {
                    Debug.LogWarning($"Cannot load {prefix} music: {e.Message}");
                    tracks = Array.Empty<Track>();
                }
                next = tracks.Length;
            }

            public bool Enabled
            {
                get => enabled;
                set
                {
                    enabled = value;
                    PlayerPrefs.SetInt(prefix + ".MusicEnabled", value ? 1 : 0);
                }
            }

            public float Volume
            {
                get => volume;
                set
                {
                    volume = Mathf.Clamp01(value);
                    PlayerPrefs.SetFloat(prefix + ".MusicVolume", volume);
                }
            }

            Track TakeTrack()
            {
                if (next == tracks.Length)
                {
                    for (int i = tracks.Length - 1; i > 0; --i)
                    {
                        int j = shuffle.Next(i + 1);
                        (tracks[i], tracks[j]) = (tracks[j], tracks[i]);
                    }
                    if (tracks.Length > 1 && tracks[0]?.file == last?.file)
                        (tracks[0], tracks[1]) = (tracks[1], tracks[0]);
                    next = 0;
                }
                return last = tracks[next++];
            }

            internal void Tick(bool active, float step, bool keepPosition)
            {
                bool audible = active && enabled && volume > 0;
                if (!audible && request == null && (!source.clip || (paused && keepPosition))) return;
                if (request != null && request.isDone) FinishLoad();
                if (!audible)
                {
                    fade = Mathf.MoveTowards(fade, 0, step);
                    source.volume = volume * gain * fade;
                    if (fade > 0) return;
                    if (!keepPosition) Skip();
                    else if (source.isPlaying)
                    {
                        source.Pause();
                        paused = true;
                    }
                    return;
                }
                if (paused)
                {
                    source.UnPause();
                    paused = false;
                    return;
                }
                if (!source.isPlaying)
                {
                    if (request == null && failures < tracks.Length) StartTrack();
                    return;
                }
                fade = Mathf.MoveTowards(fade, 1, step);
                source.volume = volume * gain * fade;
            }

            void StartTrack()
            {
                Skip();
                var track = TakeTrack();
                try
                {
                    var path = Resolve(track.file);
                    if (!File.Exists(path)) throw new FileNotFoundException(path);
                    gain = Mathf.Pow(10, track.gain_db / 20);
                    request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, Format(path));
                    ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = true;
                    request.SendWebRequest();
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Cannot load music: " + e.Message);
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
                source.clip = clip;
                source.Play();
            }

            public void Skip()
            {
                request?.Abort();
                request?.Dispose();
                request = null;
                fade = 0;
                paused = false;
                if (!source || !source.clip) return;
                source.Stop();
                source.volume = 0;
                Destroy(source.clip);
                source.clip = null;
            }
        }
    }
}
