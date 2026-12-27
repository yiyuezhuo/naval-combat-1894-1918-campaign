using System.Collections.Generic;
using System.Threading.Tasks;
using NavalCombat.Unity;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace Campaign3
{
    internal sealed class CouncilChamber : MonoBehaviour
    {
        CouncilScene scene;
        public RenderTexture Picture { get; private set; }

        public async Task<bool> ArrangeAsync(Officer head, List<Officer> delegates)
        {
            transform.position = new Vector3(0, -15000, 0);
            var token = destroyCancellationToken;
            try
            {
                scene = await CouncilScene.LoadAsync(ContentFiles.Current, transform, delegates.Count, token);
                if (token.IsCancellationRequested || !isActiveAndEnabled)
                {
                    scene.Dispose();
                    scene = null;
                    return false;
                }
                for (int i = 0; i < delegates.Count; i++) Actor(delegates[i], scene.Seats[i]);
                Actor(head, scene.Chair);
                Picture = new RenderTexture(1280, 560, 24) { name = "War council chamber" };
                Picture.Create();
                scene.View.targetTexture = Picture;
                RenderPipelineManager.beginCameraRendering += BeforeCamera;
                RenderPipelineManager.endCameraRendering += AfterCamera;
                return true;
            }
            catch (System.OperationCanceledException) when (token.IsCancellationRequested) { return false; }
            catch (System.Exception e)
            {
                Debug.LogWarning($"Cannot load the war council room. Using portraits. {e.Message}");
                return false;
            }
        }

        public void Highlight(int seat) => scene?.Highlight(seat);

        void Actor(Officer officer, Pose seat)
        {
            var definition = AvatarDefinition.FromCompressedString(officer.Appearance.Trim());
            var actor = new GameObject(officer.Name);
            actor.transform.SetParent(transform, false);
            actor.transform.SetLocalPositionAndRotation(seat.position, seat.rotation);
            actor.layer = CouncilScene.Layer;
            var avatar = actor.AddComponent<DynamicCharacterAvatar>();
            var pose = Resources.Load<RuntimeAnimatorController>(definition.RaceName is "Human Female 3.0" or "Anime Female" ? "OfficerInspectionFemale" : "OfficerInspection");
            avatar.animationController = pose;
            CharacterAnimations.CharacterClipSettings.ConfigureController(avatar, pose);
            avatar.CharacterUpdated ??= new UMADataEvent();
            avatar.CharacterUpdated.AddListener(data =>
            {
                if (data == null || data.cancelled) return;
                foreach (var child in actor.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = CouncilScene.Layer;
                var animator = actor.GetComponent<Animator>();
                if (animator != null)
                {
                    animator.runtimeAnimatorController = pose;
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
            });
            avatar.LoadAvatarDefinition(definition);
        }

        void BeforeCamera(ScriptableRenderContext context, Camera camera)
        {
            foreach (var light in scene.Lights) light.enabled = camera == scene.View;
        }

        void AfterCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera == scene.View)
                foreach (var light in scene.Lights) light.enabled = false;
        }

        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RenderPipelineManager.endCameraRendering -= AfterCamera;
            if (scene?.View != null) scene.View.targetTexture = null;
            if (Picture != null) { Picture.Release(); Destroy(Picture); }
            scene?.Dispose();
        }
    }
}
