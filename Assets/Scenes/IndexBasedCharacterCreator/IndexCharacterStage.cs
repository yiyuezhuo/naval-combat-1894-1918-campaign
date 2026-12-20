using System;
using System.Collections.Generic;
using System.Linq;
using NavalCombat.Avalonia.Resources;
using NavalCombat.Unity;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace IndexedCharacters
{
    public sealed partial class IndexCharacterCreator
    {
        enum Background { Solid, Studio, Bridge }
        const string BackgroundKey = "Creator.Background";
        const string ShipKey = "Creator.BridgeShip";
        static readonly int StageParams = Shader.PropertyToID("_Stage");

        Background background;
        bool loadingBridge;
        DropdownField cameraMode;
        Button bridgeShip;
        Button[] backgrounds;
        List<ShipClass> ships;
        NavalBridgePreview bridge;
        Mesh backdrop;
        Material backdropMaterial;
        Transform stageQuad, leftFoot, rightFoot;
        static readonly int LeftFoot = Shader.PropertyToID("_LeftFoot");
        static readonly int RightFoot = Shader.PropertyToID("_RightFoot");

        bool OnBridge => background == Background.Bridge && bridge?.Ship != null;

        void SetupBackground()
        {
            cameraMode = root.Q<DropdownField>("cameraMode");
            bridgeShip = root.Q<Button>("bridgeShip");
            bridgeShip.clicked += OpenBridgePicker;
            SetupPositionTools();
            backgrounds = new[] { root.Q<Button>("solid"), root.Q<Button>("studio"), root.Q<Button>("bridge") };
            foreach (Background mode in Enum.GetValues(typeof(Background)))
                backgrounds[(int)mode].clicked += () => SwitchBackground(mode);
            var saved = PlayerPrefs.GetInt(BackgroundKey, (int)Background.Studio);
            SwitchBackground(saved >= 0 && saved < backgrounds.Length ? (Background)saved : Background.Studio);
        }

        void LocalizeBackground()
        {
            root.Q("backgroundModes").tooltip = T("Background");
            root.Q<Button>("solid").text = T("Solid");
            root.Q<Button>("studio").text = T("Studio");
            root.Q<Button>("bridge").text = T("Bridge");
            root.Q<Button>("moveCharacter").text = T("MoveCharacter");
            root.Q<Button>("resetPosition").text = T("ResetPosition");
            root.Q<Label>("positionHint").text = T("PositionHint");
            UpdateShipButton();
        }

        void UpdateShipButton()
        {
            var button = root.Q<Button>("bridgeShip");
            var ship = bridge?.Ship;
            button.text = ship == null ? T("LoadingBridge") : NavalDisplayNames.Global(ship.name) + "…";
            button.tooltip = ShipyardController.S("OpenClass");
        }

        void OpenBridgePicker()
        {
            if (!OnBridge || editorDialog != null) return;
            var box = OpenDialog("bridgeDialog", ShipyardController.S("SelectClass"));
            var list = ShipyardController.AddClassPicker(box, ships, bridge.Ship);
            void Open()
            {
                if (list.selectedItem is not ShipClass selected) return;
                CloseDialog();
                if (selected != bridge.Ship) SelectShip(selected);
            }
            var actions = new VisualElement { name = "bridgeActions" };
            actions.AddToClassList("row");
            var count = new Label();
            var open = new Button(Open) { name = "openBridge", text = ShipyardController.S("Open") };
            open.AddToClassList("primary");
            void UpdateSelection()
            {
                count.text = $"{list.itemsSource.Count} / {ships.Count}";
                open.SetEnabled(list.selectedItem != null);
            }
            list.itemsSourceChanged += UpdateSelection;
            list.selectionChanged += _ => UpdateSelection();
            list.itemsChosen += _ => Open();
            box.Q<TextField>("classSearch").RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;
                e.StopPropagation();
                Open();
            });
            actions.Add(count);
            actions.Add(open);
            actions.Add(new Button(CloseDialog) { name = "cancelBridge", text = T("Cancel") });
            box.Add(actions);
            UpdateSelection();
        }

        void SwitchBackground(Background mode)
        {
            if (background != mode) ClearPlacement();
            background = mode;
            for (int i = 0; i < backgrounds.Length; i++)
                backgrounds[i].EnableInClassList("selected", i == (int)mode);
            bridgeShip.style.display = mode == Background.Bridge ? DisplayStyle.Flex : DisplayStyle.None;
            if (mode == Background.Bridge && ships == null)
            {
                if (!loadingBridge) LoadBridge();
                return;
            }
            if (mode == Background.Bridge && bridge?.Ship == null)
            {
                string saved = PlayerPrefs.GetString(ShipKey);
                SelectShip(ships.FirstOrDefault(s => s.objectId == saved) ??
                    ships.FirstOrDefault(s => s.name.english == "Mikasa") ?? ships[0]);
                return;
            }
            ApplyBackground();
        }

        async void LoadBridge()
        {
            var token = destroyCancellationToken;
            loadingBridge = true;
            bridgeShip.SetEnabled(false);
            UpdateShipButton();
            try
            {
                var available = await NavalBridgePreview.ReadShipsAsync(token);
                if (token.IsCancellationRequested) return;
                if (available.Count == 0) throw new InvalidOperationException(T("BridgeUnavailable"));
                ships = available;
                loadingBridge = false;
                bridgeShip.SetEnabled(true);
                if (background == Background.Bridge) SwitchBackground(background);
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) return;
                loadingBridge = false;
                if (background != Background.Bridge) return;
                SwitchBackground(Background.Studio);
                SetStatus("BridgeUnavailable");
                Debug.LogWarning(ex.Message, this);
            }
        }

        void SelectShip(ShipClass ship)
        {
            try
            {
                bridge ??= new NavalBridgePreview(preview);
                bridge.SetShip(ship);
                ClearPlacement();
                PlayerPrefs.SetString(ShipKey, ship.objectId);
                if (statusKey == "BridgeUnavailable") SetStatus(null);
                ApplyBackground();
            }
            catch (Exception ex)
            {
                if (bridge?.Ship == null) SwitchBackground(Background.Studio);
                SetStatus("BridgeUnavailable");
                Debug.LogWarning(ex.Message, this);
            }
            UpdateShipButton();
        }

        void ApplyBackground()
        {
            bridge?.SetVisible(OnBridge);
            moveCharacter.style.display = OnBridge ? DisplayStyle.Flex : DisplayStyle.None;
            preview.clearFlags = OnBridge ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            preview.nearClipPlane = .01f;
            preview.farClipPlane = OnBridge ? 3000f : 100f;
            if (stageQuad) stageQuad.gameObject.SetActive(background != Background.Solid);
            if (avatar) avatar.transform.localPosition = StageOrigin;
            PlayerPrefs.SetInt(BackgroundKey, (int)background);
        }

        Vector3 StageOrigin => OnBridge ? Vector3.up * bridge.FloorHeight + bridge.Rotation * placement : Vector3.zero;

        void FindFeet(Animator animator)
        {
            leftFoot = rightFoot = null;
            if (!animator || !animator.isHuman) return;
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }

        Vector4 FootContact(Transform foot)
        {
            if (!foot) return Vector4.zero;
            var p = foot.position - avatar.transform.position;
            p.y += placement.y;
            return new Vector4(p.x, p.z, Mathf.Clamp01((.28f - p.y) / .16f), 0);
        }

        void DrawStage()
        {
            if (background == Background.Solid) return;
            if (!backdrop)
            {
                backdrop = new Mesh { name = "Portrait backdrop" };
                backdrop.vertices = new[] { new Vector3(-.5f,-.5f), new Vector3(-.5f,.5f),
                    new Vector3(.5f,.5f), new Vector3(.5f,-.5f) };
                backdrop.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                backdrop.UploadMeshData(true);
                backdropMaterial = new Material(Resources.Load<Shader>("Creator/PortraitStage"));
                stageQuad = new GameObject("Portrait backdrop").transform;
                stageQuad.SetParent(transform, false);
                stageQuad.gameObject.AddComponent<MeshFilter>().sharedMesh = backdrop;
                var surface = stageQuad.gameObject.AddComponent<MeshRenderer>();
                surface.sharedMaterial = backdropMaterial;
                surface.shadowCastingMode = ShadowCastingMode.Off;
            }

            if (OnBridge)
            {
                bridge.UpdateSea();
                // A soft contact patch lies on the deck, in the same space as the character.
                stageQuad.SetPositionAndRotation(avatar.transform.position + Vector3.up * (.012f - placement.y),
                    Quaternion.Euler(90, 0, 0));
                stageQuad.localScale = new Vector3(2, 2, 1);
                backdropMaterial.SetVector(StageParams, Vector4.zero);
                backdropMaterial.SetVector(LeftFoot, FootContact(leftFoot));
                backdropMaterial.SetVector(RightFoot, FootContact(rightFoot));
            }
            else
            {
                var camera = preview.transform;
                var feet = preview.WorldToViewportPoint(avatar.transform.position);
                float distance = Mathf.Max(20, feet.z + 3);
                float height = 2 * (preview.orthographic ? preview.orthographicSize
                    : distance * Mathf.Tan(preview.fieldOfView * Mathf.Deg2Rad * .5f));
                stageQuad.SetPositionAndRotation(camera.position + camera.forward * distance, camera.rotation);
                stageQuad.localScale = new Vector3(height * preview.aspect, height, 1);
                backdropMaterial.SetVector(StageParams, new Vector4(preview.aspect, feet.y, zoom, feet.x));
            }
        }

        void ReleaseStage()
        {
            bridge?.Dispose();
            if (stageQuad) Destroy(stageQuad.gameObject);
            if (backdrop) Destroy(backdrop);
            if (backdropMaterial) Destroy(backdropMaterial);
        }
    }
}
