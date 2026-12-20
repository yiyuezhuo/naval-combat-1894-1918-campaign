using NavalCombat.Unity;
using System.Collections.Generic;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace Campaign3
{
    internal sealed class CouncilChamber : MonoBehaviour
    {
        const int Layer = 28;
        readonly List<Material> finishes = new();
        readonly List<Vector3> places = new();
        Camera view;
        Light lamp;
        Transform marker;
        public RenderTexture Picture { get; private set; }

        Material Finish(Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { color = color };
            finishes.Add(material);
            return material;
        }

        Transform Block(string label, Vector3 center, Vector3 size, Material finish)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(part.GetComponent<Collider>());
            part.name = label;
            part.layer = Layer;
            part.transform.SetParent(transform, false);
            part.transform.localPosition = center;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = finish;
            return part.transform;
        }

        public void Arrange(Officer head, List<Officer> delegates)
        {
            transform.position = new Vector3(0, -15000, 0);
            var walnut = Finish(new Color(.35f,.22f,.14f));
            var oak = Finish(new Color(.53f,.36f,.22f));
            var wall = Finish(new Color(.27f,.36f,.34f));
            var brass = Finish(new Color(.8f,.65f,.34f));
            var paper = Finish(new Color(.88f,.83f,.68f));
            Block("Floor", new Vector3(0,-.1f,0), new Vector3(14,.2f,13), oak);
            Block("Panelled wall", new Vector3(0,2.4f,3.5f), new Vector3(14,4.8f,.12f), wall);
            Block("Wainscot", new Vector3(0,.6f,3.4f), new Vector3(14,1.2f,.12f), walnut);
            Block("Chair rail", new Vector3(0,1.22f,3.3f), new Vector3(14,.08f,.12f), brass);
            for (int i = -5; i <= 5; i++)
                Block("Panel molding", new Vector3(i*1.15f,.6f,3.30f), new Vector3(.045f,1.12f,.08f), oak);
            Block("Chart frame", new Vector3(0,2.30f,3.36f), new Vector3(3.3f,1.74f,.1f), brass);
            var map = Finish(Color.white);
            map.mainTexture = ContentFiles.Current.Chart;
            Block("Admiralty chart", new Vector3(0,2.30f,3.28f), new Vector3(3.18f,1.62f,.05f), map);
            Block("Council table", new Vector3(0,.90f,0), new Vector3(5.55f,.14f,1.55f), walnut);
            foreach (float x in new[] {-2.3f, 2.3f})
                Block("Table pedestal", new Vector3(x,.42f,0), new Vector3(.22f,.84f,1.05f), walnut);
            for (int i=0; i<delegates.Count; i++)
            {
                float x = (i - (delegates.Count - 1)*.5f)*1.05f;
                Actor(delegates[i], new Vector3(x,0,1.14f), 180);
                Block("Agenda", new Vector3(x,.98f,.48f), new Vector3(.31f,.014f,.22f), paper);
                places.Add(new Vector3(x,1.02f,.28f));
            }
            Actor(head, new Vector3(0,0,-1.22f), 0);
            marker = Block("Speaker's brass nameplate", Vector3.zero, new Vector3(.42f,.09f,.07f), brass);
            Picture = new RenderTexture(960, 420, 24) { name = "War council chamber" };
            Picture.Create();
            view = new GameObject("Council camera").AddComponent<Camera>();
            view.transform.SetParent(transform, false);
            view.transform.localPosition = new Vector3(2.15f,3.3f,-6.7f);
            view.transform.LookAt(transform.TransformPoint(new Vector3(0,1.06f,.36f)));
            view.orthographic = true; view.orthographicSize = 1.67f;
            view.nearClipPlane = .1f; view.farClipPlane = 18;
            view.cullingMask = 1 << Layer; view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = wall.color; view.targetTexture = Picture;
            lamp = new GameObject("Council window light").AddComponent<Light>();
            lamp.transform.SetParent(transform, false);
            lamp.transform.localRotation = Quaternion.Euler(38,-24,0);
            lamp.type = LightType.Directional; lamp.intensity = 1.6f; lamp.cullingMask = 1 << Layer; lamp.enabled = false;
            RenderPipelineManager.beginCameraRendering += BeforeCamera;
            RenderPipelineManager.endCameraRendering += AfterCamera;
        }

        public void Highlight(int seat) => marker.localPosition = places[seat];

        void Actor(Officer officer, Vector3 seat, float yaw)
        {
            var definition = AvatarDefinition.FromCompressedString(officer.Appearance.Trim());
            var actor = new GameObject(officer.Name);
            actor.transform.SetParent(transform, false);
            actor.transform.localPosition = seat; actor.transform.localRotation = Quaternion.Euler(0,yaw,0);
            actor.layer = Layer;
            var avatar = actor.AddComponent<DynamicCharacterAvatar>();
            var pose = Resources.Load<RuntimeAnimatorController>(definition.RaceName is "Human Female 3.0" or "Anime Female" ? "OfficerInspectionFemale" : "OfficerInspection");
            avatar.animationController = pose;
            CharacterAnimations.CharacterClipSettings.ConfigureController(avatar, pose);
            avatar.CharacterUpdated ??= new UMADataEvent();
            avatar.CharacterUpdated.AddListener(data =>
            {
                if (data == null || data.cancelled) return;
                foreach (var child in actor.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = Layer;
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

        void BeforeCamera(ScriptableRenderContext context, Camera camera) => lamp.enabled = camera == view;
        void AfterCamera(ScriptableRenderContext context, Camera camera) { if (camera == view) lamp.enabled = false; }
        void OnDestroy()
        {
            RenderPipelineManager.beginCameraRendering -= BeforeCamera;
            RenderPipelineManager.endCameraRendering -= AfterCamera;
            if (view != null) view.targetTexture = null;
            if (Picture != null) { Picture.Release(); Destroy(Picture); }
            foreach (var m in finishes) Destroy(m);
        }
    }
}
