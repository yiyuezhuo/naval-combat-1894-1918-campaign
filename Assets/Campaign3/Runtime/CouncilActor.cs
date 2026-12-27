using CharacterAnimations;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Campaign3
{
    // Keep the underlying idle running while the officer speaks. Returning to it
    // preserves the officer's individual rhythm, even on an interrupted turn.
    internal sealed class CouncilActor : System.IDisposable
    {
        readonly DynamicCharacterAvatar avatar;
        readonly AnimationClip idle, speech;
        readonly float phase, speed;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable gesture;
        Transform head;
        Quaternion glance = Quaternion.identity;

        public bool Ready => graph.IsValid();
        public float HeadHeight => head ? avatar.transform.InverseTransformPoint(head.position).y : 1.65f;

        public CouncilActor(Transform room, Officer officer, Pose seat, AnimationClip idle, AnimationClip speech,
            float phase, float speed)
        {
            this.idle = idle;
            this.speech = speech;
            this.phase = phase;
            this.speed = speed;
            var definition = AvatarDefinition.FromCompressedString(officer.Appearance.Trim());
            var actor = new GameObject(officer.Name) { layer = CouncilScene.Layer };
            actor.transform.SetParent(room, false);
            actor.transform.SetLocalPositionAndRotation(seat.position, seat.rotation);
            avatar = actor.AddComponent<DynamicCharacterAvatar>();
            CharacterClipSettings.Load().ConfigureBlend(avatar, idle, speech);
            avatar.CharacterUpdated ??= new UMADataEvent();
            avatar.CharacterUpdated.AddListener(Bind);
            avatar.LoadAvatarDefinition(definition);
        }

        void Bind(UMAData data)
        {
            if (!data || data.cancelled || !data.animator) return;
            foreach (var child in avatar.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = CouncilScene.Layer;
            var animator = data.animator;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            head = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (graph.IsValid()) graph.Destroy();
            graph = PlayableGraph.Create("Council officer");
            graph.SetTimeUpdateMode(DirectorUpdateMode.UnscaledGameTime);
            mixer = AnimationMixerPlayable.Create(graph, speech ? 2 : 1);
            AnimationPlayableOutput.Create(graph, "Council", animator).SetSourcePlayable(mixer);
            var settings = CharacterClipSettings.Load();
            var rest = AnimationClipPlayable.Create(graph, idle);
            rest.SetApplyFootIK(settings.UsesFootIK(idle));
            rest.SetTime(phase * idle.length);
            rest.SetSpeed(speed);
            mixer.ConnectInput(0, rest, 0, 1);
            if (speech)
            {
                gesture = AnimationClipPlayable.Create(graph, speech);
                gesture.SetApplyFootIK(settings.UsesFootIK(speech));
                gesture.SetSpeed(speed);
                mixer.ConnectInput(1, gesture, 0, 0);
            }
            graph.Play();
            if (speech) gesture.Pause();
        }

        public void Speak()
        {
            gesture.SetTime(0);
            gesture.Play();
        }

        public void UpdateSpeech(bool speaking)
        {
            if (gesture.GetPlayState() != PlayState.Playing) return;
            const float fade = .32f;
            float time = (float)gesture.GetTime();
            float weight = Mathf.SmoothStep(0, 1, Mathf.Min(time, speech.length - time) / fade);
            if (!speaking)
                weight = Mathf.Min(weight, Mathf.MoveTowards(mixer.GetInputWeight(1), 0, Time.unscaledDeltaTime / fade));
            mixer.SetInputWeight(0, 1 - weight);
            mixer.SetInputWeight(1, weight);
            if (time >= speech.length || (!speaking && weight == 0)) gesture.Pause();
        }

        // Apply a small correction on top of this frame's animated head pose.
        public void Face(CouncilActor other)
        {
            if (!head) return;
            var target = Quaternion.identity;
            if (other != null && other.head)
            {
                var direction = other.head.position - head.position;
                var turn = Quaternion.FromToRotation(head.forward, direction);
                target = Quaternion.Slerp(Quaternion.identity, Quaternion.RotateTowards(Quaternion.identity, turn, 40), .8f);
            }
            glance = Quaternion.Slerp(glance, target, 1 - Mathf.Exp(-8 * Time.unscaledDeltaTime));
            head.rotation = glance * head.rotation;
        }

        public void Dispose()
        {
            if (avatar) avatar.CharacterUpdated.RemoveListener(Bind);
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
