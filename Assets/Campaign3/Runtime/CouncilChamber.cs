using System.Collections.Generic;
using System.Threading.Tasks;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.Rendering;

namespace Campaign3
{
    internal sealed class CouncilChamber : MonoBehaviour
    {
        CouncilScene scene;
        readonly List<CouncilActor> actors = new();
        int speaker = -1;
        bool speaking, moving;
        float elapsed;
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
                scene.View.enabled = false;
                // Rotate the idle sequence without consuming any campaign random numbers.
                int start = new System.Random(head.Id ^ delegates[0].Id).Next(scene.Idles.Length);
                for (int i = 0; i < delegates.Count; i++)
                {
                    var idle = scene.Idles[(start + i) % scene.Idles.Length];
                    actors.Add(new CouncilActor(transform, delegates[i], scene.Seats[i], idle, scene.Speaking,
                        Mathf.Repeat(.17f + i * .38f, 1), .9f + (i * 3 % 5) * .04f));
                }
                actors.Add(new CouncilActor(transform, head, scene.Chair, scene.Presiding, null, .44f, .95f));
                // Don't spend the opening shot waiting for UMA, or expose bind poses.
                double deadline = Time.realtimeSinceStartupAsDouble + 10;
                while (actors.Exists(actor => !actor.Ready))
                {
                    if (Time.realtimeSinceStartupAsDouble > deadline)
                        throw new System.TimeoutException("Council officers did not finish loading.");
                    await Awaitable.NextFrameAsync(token);
                    if (token.IsCancellationRequested || !isActiveAndEnabled) return false;
                }
                Picture = new RenderTexture(1280, 560, 24) { name = "War council chamber" };
                Picture.Create();
                scene.View.targetTexture = Picture;
                scene.View.enabled = true;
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

        void LateUpdate()
        {
            if (speaker < 0) return;
            var chair = actors[^1];
            chair.Face(actors[speaker]);
            for (int i = 0; i < scene.Seats.Count; i++)
                actors[i].Face(i == speaker ? chair : null);
        }

        public void Highlight(int seat, bool presenting)
        {
            if (!Picture) return; // The dialog will send the latest turn once ready.
            speaking = presenting;
            if (speaker == seat) return;
            elapsed = speaker < 0 && seat == 0 && presenting ? -scene.Opening : 0;
            speaker = seat;
            moving = true;
            scene.Highlight(seat);
            scene.FrameSpeaker(seat, actors[seat].HeadHeight);
        }

        void Update()
        {
            if (speaker < 0) return;
            if (moving)
            {
                elapsed += Time.unscaledDeltaTime;
                if (elapsed >= 0)
                {
                    moving = elapsed < scene.Transition;
                    scene.MoveCamera(moving ? elapsed / scene.Transition : 1);
                    if (!moving && speaking) actors[speaker].Speak();
                }
            }
            for (int i = 0; i < scene.Seats.Count; i++)
                actors[i].UpdateSpeech(i == speaker && speaking);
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
            foreach (var actor in actors) actor.Dispose();
            if (scene?.View != null) scene.View.targetTexture = null;
            if (Picture != null) { Picture.Release(); Destroy(Picture); }
            scene?.Dispose();
        }
    }
}
