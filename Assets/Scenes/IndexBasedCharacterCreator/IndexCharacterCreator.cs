using System;
using System.Collections.Generic;
using System.Linq;
using CharacterAnimations;
using NavalCombat.Unity;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace IndexedCharacters
{
    [RequireComponent(typeof(UIDocument))]
    public sealed partial class IndexCharacterCreator : MonoBehaviour
    {
        public const string SceneName = "Index Based Character Creator";
        public const string ScenePath = "Assets/Scenes/" + SceneName + ".unity";
        [SerializeField] Font interfaceFont;
        [SerializeField] AnimationClip[] originalAnimations;
        AnimationClip selectedClip;
        CharacterClipPlayer clipPlayer;
        [SerializeField] UMARandomizer[] randomProfiles = Array.Empty<UMARandomizer>();
        [SerializeField] UMAPreset[] presets = Array.Empty<UMAPreset>();
        [SerializeField, HideInInspector] string[] presetGuids = Array.Empty<string>();
        [SerializeField, HideInInspector] string[] nonHistoricalRecipes = Array.Empty<string>();
#if UNITY_EDITOR
        public void BakeAppearanceTags() => nonHistoricalRecipes = CorrectedAppearance.NonHistoricalRecipeNames();
#endif

        sealed class Request
        {
            public string appearance, name;
            public Action<string> finish;
        }

        static Request pending;
        Request request;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetRequest() => pending = null;

        public static void Open(string name, string appearance, Action<string> finish, LoadSceneMode mode = LoadSceneMode.Single)
        {
            if (finish == null) throw new ArgumentNullException(nameof(finish));
            if (pending != null) throw new InvalidOperationException("The character creator is already opening.");
            pending = new Request { name = name, appearance = appearance, finish = finish };
            try { SceneManager.LoadScene(SceneName, mode); }
            catch { pending = null; throw; }
        }

        readonly Dictionary<string, AvatarDefinition> drafts = new Dictionary<string, AvatarDefinition>();
        static readonly string[] StandardModels = { "Anime Female", "Human Male 3.0", "Human Female 3.0" };
        string lastStandardModel = "Human Female 3.0";
        List<RaceData> races;
        List<UMAWardrobeRecipe> recipes;
        UMARandomAvatar randomizer;
        DynamicCharacterAvatar avatar;
        VisualElement root, viewport, inspector;
        DropdownField race;
        Toggle fullModels;
        Label status;
        ScrollView controls;
        Camera preview;
        SkinnedMeshRenderer[] renderers = Array.Empty<SkinnedMeshRenderer>();
        float zoom = 1, angle = 12;
        readonly KeyboardZoom keyboardZoom = new();
        float yaw = 180, panScale;
        float? pitch;
        Vector3 pan;
        bool closeUp;
        int dragPointer = -1, dragButton;
        bool ready, leaving, needsRefresh;
        int pendingFrame;
        string section = "Body";
        string group, slot, colorName;
        AppearanceLibrary library;
        VisualElement editorDialog;

        void Start()
        {
            GameMusic.EnterStrategy();
            request = pending;
            pending = null;
            NavalHostServices.InitializeLanguage();
            library = new AppearanceLibrary(Application.persistentDataPath);
            root = GetComponent<UIDocument>().rootVisualElement;
            GameUiTheme.AttachDropdowns(root);
            viewport = root.Q("viewport");
            inspector = root.Q("inspector");
            controls = root.Q<ScrollView>("controls");
            status = root.Q<Label>("status");
            race = root.Q<DropdownField>("race");
            fullModels = root.Q<Toggle>("fullModels");
            var tabs = root.Q("tabs");
            foreach (var caption in new[] { "Body", "Wardrobe", "Colors", "Presets" })
                tabs.Add(new Button(() => { section = caption; Refresh(); }) { name = caption });
            Bind("copy", () => { GUIUtility.systemCopyBuffer = Export(); SetStatus("Copied"); });
            Bind("import", () => LoadDefinition(Parse(GUIUtility.systemCopyBuffer)));
            var mods = root.Q<Button>("mods");
            mods.style.display = WardrobeMods.Supported ? DisplayStyle.Flex : DisplayStyle.None;
            mods.clicked += WardrobeMods.OpenFolder;
#if UNITY_EDITOR
            var paste = root.Q<Button>("import");
            metadataMode = new Toggle { name = "editMetadata" };
            paste.parent.Insert(paste.parent.IndexOf(paste), metadataMode);
            metadataMode.RegisterValueChangedCallback(_ => { if (ready) Refresh(); });
#endif
            Bind("load", () => OpenAppearanceList(false));
            Bind("save", () => OpenAppearanceList(true));
            Bind("apply", () => Finish(Export()));
            Bind("cancel", () => Finish(null));
            Bind("frame", () => FrameCharacter(!closeUp));
            Bind("resetView", () =>
            {
                yaw = 180;
                pitch = null;
                FrameCharacter(false);
            });
            root.Q<Button>("cancel").style.display = request == null ? DisplayStyle.None : DisplayStyle.Flex;
            root.Q<Button>("apply").style.display = request == null ? DisplayStyle.None : DisplayStyle.Flex;
            SetupLanguage();
            EnableEditing(false);
            try
            {
                var index = UMAAssetIndexer.Instance;
                recipes = index.GetAllAssets<UMAWardrobeRecipe>().Where(r => r != null).ToList();
                races = index.GetAllAssets<RaceData>().Where(r => r != null).OrderBy(r => r.raceName).ToList();
                UpdateModelChoices();
                if (!race.choices.Contains(lastStandardModel)) lastStandardModel = race.choices.First();
                LoadPresets();
                fullModels.RegisterValueChangedCallback(_ => Run(() =>
                {
                    var current = avatar.activeRace.name;
                    UpdateModelChoices();
                    if (race.choices.Contains(current)) race.SetValueWithoutNotify(current);
                    else ChangeModel(lastStandardModel);
                }));
                race.RegisterValueChangedCallback(e =>
                {
                    if (e.target == race) Run(() => ChangeModel(e.newValue));
                });
                randomizer = gameObject.AddComponent<UMARandomAvatar>();
                randomizer.RandomizeOnStart = false;
                randomizer.Randomizers.AddRange(randomProfiles.Where(p => p != null));
                SetupAnimationPreview();
                SetupStage();
                var initial = request == null ? library.LoadStandalone() : request.appearance;
                if (string.IsNullOrEmpty(initial))
                    LoadDefinition(DefaultDefinition(lastStandardModel));
                else LoadDefinition(Parse(initial));
            }
            catch (Exception error)
            {
                root.Q<Button>("import").SetEnabled(races != null && preview != null);
                root.Q<Button>("load").SetEnabled(races != null && preview != null);
                SetStatus(null); status.text = error.Message;
            }
        }

        bool HasModel(string model) => races.Any(r => r.raceName == model);

        void UpdateModelChoices()
        {
            race.choices = fullModels.value ? races.Select(r => r.raceName).ToList() : StandardModels.Where(HasModel).ToList();
        }

        void SelectModel(string model)
        {
            if (StandardModels.Contains(model)) lastStandardModel = model;
            else if (!fullModels.value)
            {
                // Loading a saved appearance or preset can select a model outside the short list.
                fullModels.SetValueWithoutNotify(true);
                UpdateModelChoices();
            }
            race.SetValueWithoutNotify(model);
        }

        AvatarDefinition DefaultDefinition(string model)
        {
            string presetName = model switch
            {
                "Human Male 3.0" => "Tōgō Heihachirō",
                "Human Female 3.0" => "Edwardian Blouse and Skirt 1900s",
                "Anime Female" => "British Redcoat A",
                _ => null
            };
            var preset = presets.FirstOrDefault(p => p != null && p.name == presetName && p.Definition.RaceName == model);
            if (preset != null) return preset.Definition;
            var available = recipes.Where(r => CorrectedAppearance.Compatible(r, races.First(m => m.raceName == model)));
            var initial = new[] { "Chest", "Legs", "Feet", "Hair" }.Select(s => available.FirstOrDefault(r => r.wardrobeSlot == s))
                .Where(r => r != null).Select(r => r.name).ToArray();
            return new AvatarDefinition { RaceName = model, Wardrobe = initial };
        }

        AvatarDefinition Parse(string input)
        {
            string text = input?.Trim().Replace("\r\n", "\n");
            if (string.IsNullOrEmpty(text) || !(text.StartsWith("AA*") || text.StartsWith("BB*")))
                throw new FormatException(T("PasteError"));
            var definition = AvatarDefinition.FromCompressedString(text);
            if (!HasModel(definition.RaceName)) throw new FormatException(T("ModelError"));
            foreach (string item in definition.Wardrobe ?? Array.Empty<string>())
                if (UMAAssetIndexer.Instance.GetRecipe(item, false) == null) throw new FormatException(T("ClothingError", item));
            return definition;
        }

        void ChangeModel(string model)
        {
            if (!ready || avatar.activeRace.name == model) return;
            drafts[avatar.activeRace.name] = avatar.GetAvatarDefinition(true, true);
            LoadDefinition(drafts.TryGetValue(model, out var saved) ? saved : DefaultDefinition(model));
        }

        void LoadDefinition(AvatarDefinition definition)
        {
            var obj = new GameObject("Appearance preview");
            obj.transform.SetParent(transform, false);
            obj.transform.localPosition = StageOrigin;
            var next = obj.AddComponent<DynamicCharacterAvatar>();
            var player = CharacterClipPlayer.Attach(next);
            player.Play(selectedClip, footIK: true);
            next.CharacterCreated ??= new UMADataEvent();
            next.CharacterCreated.AddListener(data =>
            {
                if (avatar != next) return;
                ready = true;
                renderers = next.GetComponentsInChildren<SkinnedMeshRenderer>();
                FindFeet(next.GetComponent<Animator>());
                needsRefresh = true;
                SetStatus(null);
            });
            try { next.LoadAvatarDefinition(definition); }
            catch { obj.SetActive(false); Destroy(obj); throw; }
            if (avatar != null) { avatar.gameObject.SetActive(false); Destroy(avatar.gameObject); }
            avatar = next;
            clipPlayer = player;
            ready = false;
            renderers = Array.Empty<SkinnedMeshRenderer>();
            SelectModel(definition.RaceName);
            group = slot = colorName = null;
            EnableEditing(false);
            SetStatus("Generating");
        }

        void Bind(string id, Action action) => root.Q<Button>(id).clicked += () => Run(action);
        void Run(Action action)
        {
            if (leaving) return;
            try { action(); }
            catch (Exception error) { SetStatus(null); status.text = error.Message; }
        }

        void EnableEditing(bool enabled)
        {
            inspector.SetEnabled(enabled);
            foreach (var id in new[] { "copy", "save", "load", "apply", "import" }) root.Q<Button>(id).SetEnabled(enabled);
        }

        string Export()
        {
            if (!ready || avatar.UpdatePending()) throw new InvalidOperationException(T("Wait"));
            return avatar.GetAvatarDefinition(true, true).ToCompressedString();
        }

        void Finish(string value)
        {
            if (request == null || leaving) return;
            request.finish(value);
            leaving = true;
        }

        void Update()
        {
            if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                if (cancelConfirmation != null) cancelConfirmation();
                else if (editorDialog != null) CloseDialog();
                else if (request != null) Run(() => Finish(null));
            }
            if (ready && !leaving && editorDialog == null && cancelConfirmation == null && keyboardZoom.TryRead(viewport, out var deltaY))
                ZoomView(deltaY);
            if (!ready || leaving || !needsRefresh || Time.frameCount <= pendingFrame || avatar.UpdatePending()) return;
            needsRefresh = false;
            EnableEditing(true);
            renderers = avatar.GetComponentsInChildren<SkinnedMeshRenderer>();
            Refresh();
        }

        void Rebuild()
        {
            needsRefresh = true;
            pendingFrame = Time.frameCount;
            EnableEditing(false);
            avatar.BuildCharacter(true);
        }

        void SetupAnimationPreview()
        {
            var library = root.Q<DropdownField>("animationLibrary");
            var motion = root.Q<DropdownField>("animationClip");
            var settings = CharacterClipSettings.Load();
            var libraries = new[]
            {
                (clips: settings.LibraryOne.Clips, initial: "Idle_Loop"),
                (clips: settings.LibraryTwo.Clips, initial: "Idle_FoldArms_Loop"),
                (clips: originalAnimations, initial: "Chal_Idle"),
                (clips: settings.Mixamo.Clips, initial: "Catwalk Idle"),
                (clips: settings.Custom?.Clips, initial: (string)null)
            };
            void SelectClip()
            {
                selectedClip = libraries[library.index].clips[motion.index];
                if (clipPlayer) clipPlayer.Play(selectedClip, footIK: true);
            }
            void SelectLibrary()
            {
                var selected = libraries[library.index];
                motion.choices = selected.clips.Select(c => c.name).ToList();
                motion.SetValueWithoutNotify(selected.initial ?? motion.choices[0]);
                SelectClip();
            }
            library.RegisterValueChangedCallback(e => { if (e.target == library) SelectLibrary(); });
            motion.RegisterValueChangedCallback(e => { if (e.target == motion) SelectClip(); });
            Bind("replay", SelectClip);
            SelectLibrary();
        }

        void SetupStage()
        {
            preview = new GameObject("Portrait camera").AddComponent<Camera>();
            preview.transform.SetParent(transform, false);
            preview.clearFlags = CameraClearFlags.SolidColor;
            preview.backgroundColor = new Color(.24f,.31f,.34f);
            preview.orthographic = true;
            preview.fieldOfView = 40f;
            SetupBackground();
            var light = new GameObject("Portrait light").AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.type = LightType.Directional;
            light.intensity = 1.5f;
            light.transform.rotation = Quaternion.Euler(28,165,0);

            viewport.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target != viewport || dragPointer >= 0 || e.button is not (0 or 1 or 2)) return;
                dragPointer = e.pointerId;
                dragButton = e.button;
                if (dragButton == 0 && positioning) BeginPlacement(e.localPosition);
                viewport.CapturePointer(dragPointer);
                e.StopPropagation();
            });
            viewport.RegisterCallback<PointerMoveEvent>(DragView);
            viewport.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button == dragButton) EndDrag(e.pointerId);
            });
            viewport.RegisterCallback<PointerCancelEvent>(e => EndDrag(e.pointerId));
            viewport.RegisterCallback<PointerCaptureOutEvent>(e =>
            {
                if (e.pointerId == dragPointer)
                {
                    dragPointer = -1;
                    moveAxis = -1;
                }
            });
            viewport.RegisterCallback<WheelEvent>(e =>
            {
                ZoomView(e.delta.y);
                e.StopPropagation();
            });
        }

        // Same exponential wheel response as the 3D naval view. Keep the focus fixed.
        void ZoomView(float deltaY) => zoom = Mathf.Clamp(zoom * Mathf.Exp(-deltaY * .2f * .12f), .05f, 4f);

        void EndDrag(int pointer)
        {
            if (pointer != dragPointer) return;
            dragPointer = -1;
            moveAxis = -1;
            viewport.ReleasePointer(pointer);
        }

        void DragView(PointerMoveEvent e)
        {
            if (dragPointer != e.pointerId || !viewport.HasPointerCapture(e.pointerId)) return;
            var delta = e.deltaPosition;
            if (moveAxis >= 0)
                DragPlacement(e.localPosition);
            else if (dragButton == 0)
                angle -= delta.x * .5f;
            else if (e.shiftKey || Keyboard.current?.shiftKey.isPressed == true)
            {
                yaw += delta.x * .2f;
                pitch = Mathf.Clamp((pitch ?? DefaultPitch) + delta.y * .2f, OnBridge ? 5 : 0, 89);
            }
            else
            {
                // Pan in the image plane at the focus depth, including in orthographic mode.
                var view = preview.transform;
                pan += (view.up * delta.y - view.right * delta.x) * panScale;
            }
            e.StopPropagation();
        }

        void FrameCharacter(bool face)
        {
            pan = Vector3.zero;
            closeUp = face;
            zoom = face ? 2.3f : 1;
        }

        // Match the original bridge, fixed-scale and orthographic framing.
        float DefaultPitch => OnBridge ? 10.2f : cameraMode.index == 0 ? 0 : 5.32f;

        void LateUpdate()
        {
            if (preview == null || avatar == null) return;
            Rect area = viewport.worldBound, window = root.worldBound;
            if (area.width < 1 || area.height < 1 || window.width < 1 || window.height < 1) return;
            preview.rect = new Rect(area.x / window.width, 1-area.yMax/window.height, area.width/window.width, area.height/window.height);
            avatar.transform.rotation = Quaternion.Euler(0, angle, 0);
            bool autoFit = cameraMode.index == 0;
            preview.orthographic = autoFit && !OnBridge;
            Vector3 target = avatar.transform.position + Vector3.up * (closeUp ? 1.6f : 1f);
            float halfHeight = OnBridge ? 1.18f : 1.14f;
            if (autoFit && renderers.Length > 0 && renderers[0] != null)
            {
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) if (r != null) bounds.Encapsulate(r.bounds);
                float height = Mathf.Max(.3f, bounds.size.y);
                target = bounds.center + Vector3.up * (closeUp ? height * .32f : 0);
                halfHeight = Mathf.Max(height * .57f, bounds.extents.x / Mathf.Max(.1f, preview.aspect) * 1.1f);
            }

            halfHeight /= zoom;
            float distance = 6;
            if (preview.orthographic)
                preview.orthographicSize = halfHeight;
            else
            {
                float tangent = Mathf.Tan(preview.fieldOfView * .5f * Mathf.Deg2Rad);
                distance = OnBridge ? halfHeight * 1.1f / tangent : 4.64f / zoom;
                halfHeight = distance * tangent;
            }
            panScale = 2 * halfHeight / area.height;
            var rotation = Quaternion.Euler(pitch ?? DefaultPitch, yaw, 0);
            var forward = rotation * Vector3.forward;
            var position = target + pan - forward * distance;
            preview.transform.SetPositionAndRotation(position, rotation);
            if (OnBridge)
            {
                // Hide foreground rails in portraits, but reveal the deck when pulling back.
                float depth = Vector3.Dot(avatar.transform.position + Vector3.up - position, forward);
                // Steep angles need extra clearance for the head and hat.
                float clearance = .7f + .6f * Mathf.Abs(forward.y);
                float cut = (Mathf.Min(depth, distance) - clearance) * Mathf.InverseLerp(.4f, .95f, zoom);
                preview.nearClipPlane = Mathf.Max(.03f, cut);
            }
            DrawStage();
            if (positioning) viewport.MarkDirtyRepaint();
        }
    }
}
