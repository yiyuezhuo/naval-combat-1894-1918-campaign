using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using CharacterAnimations;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Campaign3
{
    // A room owns all its runtime assets. In particular, tiled and clamped textures
    // must not change sampling or extend the lifetime of shared campaign pictures.
    internal sealed class CouncilScene : IDisposable
    {
        const string Directory = "Campaign3/Council/";
        public const int Layer = 28;
        public Pose Chair { get; private set; }
        public readonly List<Pose> Seats = new();
        public readonly List<Light> Lights = new();
        public Camera View { get; private set; }
        public AnimationClip[] Idles { get; private set; }
        public AnimationClip Presiding { get; private set; }
        public AnimationClip Speaking { get; private set; }
        public float Opening { get; private set; }
        public float Transition { get; private set; }

        readonly ContentFiles files;
        readonly Transform root;
        readonly List<Pose> markers = new();
        readonly List<(float yaw, float shift)> shots = new();
        float distance, shotSize, pitch, headOffset;
        Pose from, to;
        float fromSize;
        readonly Dictionary<string, Material> materials = new();
        readonly CouncilModels models = new();
        readonly Dictionary<(string file, bool clamp, bool inverseAlpha, int mip), Texture2D> textures = new();
        Transform speaker;

        CouncilScene(ContentFiles files, Transform parent)
        {
            this.files = files;
            root = new GameObject("Council scenery").transform;
            root.gameObject.SetActive(false);
            root.SetParent(parent, false);
        }

        public static Task<CouncilScene> LoadAsync(ContentFiles files, Transform parent, int count, CancellationToken token)
        {
            // Build each candidate in isolation. An invalid pack can fail part-way
            // through a room and ContentFiles will try the next lower layer.
            return files.ReadAsync(Directory + "Scene.xml", async path =>
            {
                token.ThrowIfCancellationRequested();
                var xml = XElement.Load(path);
                var scene = new CouncilScene(files, parent);
                try
                {
                    await scene.BuildAsync(xml, count, token);
                    token.ThrowIfCancellationRequested();
                    scene.root.gameObject.SetActive(true);
                    return scene;
                }
                catch
                {
                    scene.Dispose();
                    throw;
                }
            });
        }

        static string Required(XElement node, string key) =>
            (string)node.Attribute(key) ?? throw new InvalidDataException($"Missing {key} on <{node.Name}>.");

        static float Number(string value)
        {
            float result = float.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (!float.IsFinite(result)) throw new InvalidDataException("Invalid number " + value);
            return result;
        }

        static float Scalar(XElement node, string key, float fallback) =>
            node.Attribute(key) is XAttribute a ? Number(a.Value) : fallback;

        static Vector3 Vector(XElement node, string key, Vector3 fallback = default, int dimensions = 3)
        {
            if (node.Attribute(key) is not XAttribute a) return fallback;
            var parts = a.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != dimensions) throw new InvalidDataException($"Expected {dimensions} numbers for {a}.");
            return new Vector3(Number(parts[0]), Number(parts[1]), dimensions == 3 ? Number(parts[2]) : 0);
        }

        static Color Tint(XElement node)
        {
            var c = Vector(node, "color", Vector3.one);
            return new Color(c.x, c.y, c.z);
        }

        static Pose Placement(XElement node) =>
            new(Vector(node, "position"), Quaternion.Euler(Vector(node, "rotation")));

        async Task BuildAsync(XElement xml, int count, CancellationToken token)
        {
            if (xml.Name != "council") throw new InvalidDataException("Expected <council>.");
            var layout = xml.Elements("layout").SingleOrDefault(x => (int)x.Attribute("count") == count);
            if (layout?.Element("chair") == null || layout.Elements("seat").Count() != count)
                throw new InvalidDataException($"Expected a chair and {count} seats for layout {count}.");
            Chair = Placement(layout.Element("chair"));
            foreach (var seat in layout.Elements("seat"))
            {
                var pose = Placement(seat);
                Seats.Add(pose);
                shots.Add((Scalar(seat, "shotYaw", pose.rotation.eulerAngles.y - 180), Scalar(seat, "shotShift", 0)));
                markers.Add(new Pose(Vector(seat, "marker"), Quaternion.Euler(Vector(seat, "markerRotation"))));
            }

            var motions = layout.Element("motions") ?? xml.Element("motions");
            var settings = CharacterClipSettings.Load();
            var clips = settings.LibraryOne.Clips.Concat(settings.LibraryTwo.Clips).Concat(settings.Mixamo.Clips);
            AnimationClip Clip(string name) => clips.FirstOrDefault(c => c && c.name == name.Trim())
                ?? throw new InvalidDataException($"Unknown council animation '{name}'.");
            Idles = ((string)motions?.Attribute("idles") ?? "Idle|Idle_Loop").Split('|').Select(Clip).ToArray();
            Presiding = Clip((string)motions?.Attribute("chair") ?? "Idle");
            Speaking = Clip((string)motions?.Attribute("speech") ?? "Idle_Talking_Loop");

            var camera = layout.Element("camera") ?? xml.Element("camera") ?? throw new InvalidDataException("Missing camera.");
            float size = Scalar(camera, "size", 1);
            distance = Scalar(camera, "distance", 6);
            if (size <= 0 || distance <= 0) throw new InvalidDataException("Use positive camera size and distance.");
            var shot = layout.Element("speakerCamera") ?? xml.Element("speakerCamera");
            if (shot != null)
            {
                shotSize = Scalar(shot, "size", .62f);
                pitch = Scalar(shot, "pitch", 5);
                headOffset = Scalar(shot, "headOffset", -.14f);
                Opening = Scalar(shot, "opening", 1.4f);
                Transition = Scalar(shot, "transition", .6f);
                if (shotSize <= 0 || Opening < 0 || Transition < 0)
                    throw new InvalidDataException("Use a positive speaker camera size and non-negative times.");
            }
            View = Child(root, "Council camera").AddComponent<Camera>();
            View.transform.localRotation = Quaternion.Euler(Vector(camera, "rotation"));
            View.transform.localPosition = Vector(camera, "target") - View.transform.localRotation * Vector3.forward * distance;
            View.orthographic = true;
            View.orthographicSize = size;
            View.nearClipPlane = .1f;
            View.farClipPlane = distance + 5;
            View.cullingMask = 1 << Layer;
            View.clearFlags = CameraClearFlags.SolidColor;

            foreach (var light in xml.Elements("light")) Illuminate(light);
            var definitions = xml.Elements("material").ToDictionary(m => Required(m, "id"));
            await Populate(xml.Element("set") ?? throw new InvalidDataException("Missing set."), root);
            if (xml.Element("speaker") is XElement sign)
            {
                speaker = Child(root, (string)sign.Attribute("name") ?? "Speaker").transform;
                await Populate(sign, speaker);
            }

            async Task Populate(XElement group, Transform parent)
            {
                foreach (var node in group.Elements())
                {
                    token.ThrowIfCancellationRequested();
                    if (node.Attribute("delegates") is XAttribute mask &&
                        !mask.Value.Split(' ').Contains(count.ToString(CultureInfo.InvariantCulture))) continue;
                    var type = node.Name.LocalName;
                    var name = (string)node.Attribute("name") ?? type;
                    var part = Child(parent, name, type);
                    var pose = Placement(node);
                    part.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
                    part.transform.localScale = Vector(node, "scale", Vector3.one);
                    if (type == "group")
                    {
                        await Populate(node, part.transform);
                        continue;
                    }
                    if (type == "model")
                    {
                        string file = Required(node, "file");
                        await models.PlaceAsync(files, Directory + file, part.transform, token);
                        if (node.Attribute("material") == null) continue;
                    }
                    string id = Required(node, "material");
                    if (!materials.TryGetValue(id, out var material))
                        materials.Add(id, material = Finish(definitions[id]));
                    foreach (var renderer in part.GetComponentsInChildren<Renderer>(true))
                    {
                        var slots = renderer.sharedMaterials;
                        Array.Fill(slots, material);
                        renderer.sharedMaterials = slots;
                    }
                }
            }
        }

        static GameObject Child(Transform parent, string name, string type = "group")
        {
            GameObject part;
            if (type is "group" or "model") part = new GameObject();
            else
            {
                var shape = type switch
                {
                    "cube" => PrimitiveType.Cube,
                    "quad" => PrimitiveType.Quad,
                    "cylinder" => PrimitiveType.Cylinder,
                    "sphere" => PrimitiveType.Sphere,
                    "capsule" => PrimitiveType.Capsule,
                    "plane" => PrimitiveType.Plane,
                    _ => throw new InvalidDataException("Unknown council object " + type)
                };
                part = GameObject.CreatePrimitive(shape);
                Release(part.GetComponent<Collider>());
            }
            part.name = name;
            part.layer = Layer;
            part.transform.SetParent(parent, false);
            return part;
        }

        public void Highlight(int seat)
        {
            if (speaker != null) speaker.SetLocalPositionAndRotation(markers[seat].position, markers[seat].rotation);
        }

        public void FrameSpeaker(int seat, float headHeight)
        {
            if (shotSize == 0) return; // Existing packs can keep a single fixed camera.
            var camera = View.transform;
            from = new Pose(camera.localPosition + camera.localRotation * Vector3.forward * distance, camera.localRotation);
            fromSize = View.orthographicSize;
            // Sample once so that the camera doesn't bob with the idle animation.
            var (yaw, shift) = shots[seat];
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            var target = Seats[seat].position + Vector3.up * (headHeight + headOffset);
            to = new Pose(target + rotation * Vector3.right * shift, rotation);
        }

        public void MoveCamera(float progress)
        {
            if (shotSize == 0) return;
            float t = Mathf.SmoothStep(0, 1, progress);
            var rotation = Quaternion.Slerp(from.rotation, to.rotation, t);
            var target = Vector3.Lerp(from.position, to.position, t);
            View.transform.SetLocalPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
            View.orthographicSize = Mathf.Lerp(fromSize, shotSize, t);
        }

        void Illuminate(XElement node)
        {
            var light = Child(root, (string)node.Attribute("name") ?? "Light").AddComponent<Light>();
            light.enabled = false;
            light.cullingMask = 1 << Layer;
            light.type = LightType.Directional;
            var pose = Placement(node);
            light.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            light.color = Tint(node);
            light.intensity = Scalar(node, "intensity", 1);
            float shadows = Scalar(node, "shadows", 0);
            if (shadows > 0)
            {
                light.shadows = LightShadows.Soft;
                light.shadowStrength = shadows;
            }
            if (node.Attribute("cookie") is XAttribute cookie)
            {
                light.cookie = Image(cookie.Value, false, (bool?)node.Attribute("inverseAlpha") ?? false,
                    (int?)node.Attribute("cookieMip") ?? 0);
                light.gameObject.AddComponent<UniversalAdditionalLightData>().lightCookieSize =
                    Vector(node, "cookieSize", Vector3.one, 2);
            }
            Lights.Add(light);
        }

        Material Finish(XElement node)
        {
            var color = Tint(node);
            var tiling = Vector(node, "tiling", Vector3.one, 2);
            var offset = Vector(node, "offset", default, 2);
            float gloss = Scalar(node, "gloss", .15f);
            float metal = Scalar(node, "metal", 0);
            float cutoff = Scalar(node, "cutoff", 0);
            var texture = node.Attribute("texture") is XAttribute file
                ? Image(file.Value, (bool?)node.Attribute("clamp") ?? false, false) : null;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { color = color, name = Required(node, "id") };
            if (texture != null)
            {
                material.mainTexture = texture;
                material.mainTextureScale = tiling;
                material.mainTextureOffset = offset;
            }
            material.SetFloat("_Smoothness", gloss);
            material.SetFloat("_Metallic", metal);
            if (cutoff > 0)
            {
                material.SetFloat("_AlphaClip", 1);
                material.SetFloat("_Cutoff", cutoff);
                material.EnableKeyword("_ALPHATEST_ON");
                material.renderQueue = (int)RenderQueue.AlphaTest;
            }
            return material;
        }

        Texture2D Image(string file, bool clamp, bool inverseAlpha, int mip = 0)
        {
            var key = (file, clamp, inverseAlpha, mip);
            if (textures.TryGetValue(key, out var cached)) return cached;
            return textures[key] = files.Read(Directory + file, path =>
            {
                var image = new Texture2D(2, 2, TextureFormat.RGBA32, true, inverseAlpha)
                {
                    name = Path.GetFileNameWithoutExtension(path),
                    wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat,
                    anisoLevel = 2
                };
                try
                {
                    bool process = inverseAlpha || mip > 0;
                    if (!image.LoadImage(File.ReadAllBytes(path), !process))
                        throw new InvalidDataException("Invalid image " + path);
                    if (process)
                    {
                        // A coarser mip softens the edges of the projected window frame.
                        int level = Mathf.Clamp(mip, 0, image.mipmapCount - 1);
                        var pixels = image.GetPixels32(level);
                        image.Reinitialize(Mathf.Max(1, image.width >> level), Mathf.Max(1, image.height >> level),
                            TextureFormat.RGBA32, true);
                        if (inverseAlpha)
                        {
                            for (int i = 0; i < pixels.Length; i++)
                            {
                                byte v = (byte)(255 - pixels[i].a);
                                pixels[i] = new Color32(v, v, v, 255);
                            }
                        }
                        image.SetPixels32(pixels);
                        image.Apply(true, true);
                    }
                    return image;
                }
                catch
                {
                    Release(image);
                    throw;
                }
            });
        }

        static void Release(Object obj)
        {
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }

        public void Dispose()
        {
            if (root != null) Release(root.gameObject);
            foreach (var material in materials.Values) Release(material);
            foreach (var image in textures.Values) Release(image);
            models.Dispose();
        }
    }
}
