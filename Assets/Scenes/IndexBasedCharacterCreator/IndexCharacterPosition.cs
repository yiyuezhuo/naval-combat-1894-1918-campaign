using UnityEngine;
using UnityEngine.UIElements;

namespace IndexedCharacters
{
    public sealed partial class IndexCharacterCreator
    {
        const int DeckPlane = 3;
        const float ArrowLength = 86;
        static readonly Color[] AxisColors = { new(1, .31f, .26f), new(.23f, 1, .45f), new(.24f, .67f, 1) };
        Button moveCharacter;
        Label positionValues;
        bool positioning;
        Vector3 placement;
        int moveAxis = -1;
        Plane dragPlane;
        Vector3 dragOrigin, dragPlacement;

        void SetupPositionTools()
        {
            moveCharacter = root.Q<Button>("moveCharacter");
            positionValues = root.Q<Label>("positionValues");
            moveCharacter.clicked += () => SetPositioning(!positioning);
            root.Q<Button>("resetPosition").clicked += () =>
            {
                SetPlacement(Vector3.zero);
                pan = Vector3.zero;
            };
            viewport.generateVisualContent += DrawPositionHandles;
        }

        void SetPositioning(bool enabled)
        {
            positioning = enabled;
            moveAxis = -1;
            moveCharacter.EnableInClassList("selected", enabled);
            root.Q("positionTools").style.display = enabled ? DisplayStyle.Flex : DisplayStyle.None;
            if (enabled)
            {
                // Preserve an existing composition unless the handle would be out of reach.
                if (avatar)
                {
                    var p = preview.WorldToViewportPoint(HandleOrigin);
                    if (p.z <= preview.nearClipPlane || p.x < .12f || p.x > .88f || p.y < .16f || p.y > .84f)
                        FrameCharacter(false);
                }
                ShowPosition();
            }
            viewport.MarkDirtyRepaint();
        }

        void ClearPlacement()
        {
            if (positioning) SetPositioning(false);
            if (placement != Vector3.zero) pan = Vector3.zero;
            placement = Vector3.zero;
            ShowPosition();
        }

        void ShowPosition() => positionValues.text =
            $"<color=#FF776A>X</color> {placement.x:F2}   <color=#50EF8A>Y</color> {placement.y:F2}   <color=#64B6FF>Z</color> {placement.z:F2} m";

        void SetPlacement(Vector3 value)
        {
            // The camera normally follows the avatar. Keep the view stationary during a drag.
            pan -= bridge.Rotation * (value - placement);
            placement = value;
            avatar.transform.localPosition = StageOrigin;
            ShowPosition();
        }

        Vector3 HandleOrigin => avatar.transform.position + Vector3.up * .85f;
        static Vector3 Axis(int index) => index == 0 ? Vector3.right : index == 1 ? Vector3.up : Vector3.forward;

        Vector2 ProjectHandle(Vector3 world)
        {
            var point = preview.WorldToViewportPoint(world);
            var size = viewport.contentRect.size;
            return new Vector2(point.x * size.x, (1 - point.y) * size.y);
        }

        Vector2 HandleDirection(int index, Vector2 center)
        {
            var axis = bridge.Rotation * Axis(index);
            var projected = ProjectHandle(HandleOrigin + axis * .05f) - center;
            return projected.normalized;
        }

        Ray PlacementRay(Vector2 point)
        {
            var size = viewport.contentRect.size;
            return preview.ViewportPointToRay(new Vector3(point.x / size.x, 1 - point.y / size.y, 0));
        }

        void BeginPlacement(Vector2 point)
        {
            if (!avatar || preview.WorldToViewportPoint(HandleOrigin).z <= preview.nearClipPlane) return;
            var center = ProjectHandle(HandleOrigin);
            var cursor = point - center;
            int hit = -1;
            if (cursor.magnitude < 13) hit = DeckPlane;
            else
            {
                float best = 11;
                for (int i = 0; i < 3; i++)
                {
                    var direction = HandleDirection(i, center);
                    var nearest = direction * Mathf.Clamp(Vector2.Dot(cursor, direction), 0, ArrowLength);
                    float distance = (cursor - nearest).magnitude;
                    if (distance < best) { best = distance; hit = i; }
                }
            }
            if (hit < 0) return;
            var ray = PlacementRay(point);
            var normal = hit == DeckPlane ? Vector3.up :
                Vector3.ProjectOnPlane(ray.direction, bridge.Rotation * Axis(hit)).normalized;
            if (Mathf.Abs(Vector3.Dot(normal, ray.direction)) < .04f) return;
            dragPlane = new Plane(normal, HandleOrigin);
            if (!dragPlane.Raycast(ray, out float depth)) return;
            dragOrigin = ray.GetPoint(depth);
            dragPlacement = placement;
            moveAxis = hit;
        }

        void DragPlacement(Vector2 point)
        {
            var ray = PlacementRay(point);
            if (!dragPlane.Raycast(ray, out float depth)) return;
            var delta = Quaternion.Inverse(bridge.Rotation) * (ray.GetPoint(depth) - dragOrigin);
            if (moveAxis == DeckPlane) delta.y = 0;
            else delta = Vector3.Project(delta, Axis(moveAxis));
            // Avoid runaway moves as a ray approaches the horizon.
            if (!float.IsFinite(delta.sqrMagnitude) || delta.sqrMagnitude > 10000) return;
            SetPlacement(bridge.MoveOnBridge(dragPlacement, delta));
        }

        void DrawPositionHandles(MeshGenerationContext context)
        {
            if (!positioning || !avatar || preview.WorldToViewportPoint(HandleOrigin).z <= preview.nearClipPlane) return;
            var painter = context.painter2D;
            var center = ProjectHandle(HandleOrigin);
            for (int i = 0; i < 3; i++)
            {
                var direction = HandleDirection(i, center);
                var tip = center + direction * ArrowLength;
                var end = tip - direction * 15;
                var side = Vector2.Perpendicular(direction) * 7;
                var color = i == moveAxis ? Color.yellow : AxisColors[i];
                painter.BeginPath();
                painter.MoveTo(center);
                painter.LineTo(end);
                painter.lineWidth = 7;
                painter.strokeColor = new Color(0, 0, 0, .58f);
                painter.Stroke();
                painter.BeginPath();
                painter.MoveTo(center);
                painter.LineTo(end);
                painter.lineWidth = 4;
                painter.strokeColor = color;
                painter.Stroke();
                painter.BeginPath();
                painter.MoveTo(tip);
                painter.LineTo(end + side);
                painter.LineTo(end - side);
                painter.ClosePath();
                painter.fillColor = color;
                painter.Fill();
            }
            painter.BeginPath();
            painter.Arc(center, 8, 0, 360);
            painter.fillColor = Color.yellow;
            painter.Fill();
        }
    }
}
