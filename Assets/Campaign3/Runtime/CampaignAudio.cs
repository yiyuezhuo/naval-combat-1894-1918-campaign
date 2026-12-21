using System;
using NavalCombat.Unity;
using UnityEngine;

namespace Campaign3
{
    internal enum CampaignCue
    {
        Button, SelectNavy, SelectArmy, MoveOrder, LandBattle, DeclareWar, WarDeclared,
        Landing, EnemyLanding, NavalBattle, LandVictory, LandDefeat
    }

    internal sealed class CampaignAudio : MonoBehaviour
    {
        const string EffectsKey = "Campaign.EffectsVolume";
        AudioClip[] clips;
        double[] nextAllowed;
        AudioSource effects;
        int clickFrame = -1, lastActionFrame = -1;
        NationalState state;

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
            GameMusic.EnterStrategy();
            effects = gameObject.AddComponent<AudioSource>();
            effects.playOnAwake = false;
            effects.volume = PlayerPrefs.GetFloat(EffectsKey, .45f);
            var cues = (CampaignCue[])Enum.GetValues(typeof(CampaignCue));
            clips = new AudioClip[cues.Length];
            nextAllowed = new double[cues.Length];
            foreach (var cue in cues)
                clips[(int)cue] = Resources.Load<AudioClip>("Campaign3/Audio/" + cue);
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
        }

        void OnDestroy()
        {
            Bind(null);
        }
    }
}
