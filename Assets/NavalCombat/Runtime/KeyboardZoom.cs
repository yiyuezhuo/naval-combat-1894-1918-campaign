using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

internal static class ViewKeys
{
    public static bool CanRead(VisualElement view, Keyboard keys)
    {
        if (!UnityEngine.Application.isFocused || view?.panel == null ||
            keys.ctrlKey.isPressed || keys.altKey.isPressed || keys.leftMetaKey.isPressed || keys.rightMetaKey.isPressed)
            return false;
        return !IsTextInput(view.focusController?.focusedElement as VisualElement);
    }

    public static bool IsTextInput(VisualElement element)
    {
        for (var el = element; el != null; el = el.parent)
            if (el.ClassListContains(TextInputBaseField<string>.ussClassName)) return true;
        return false;
    }
}

// Return UI Toolkit wheel units so each view keeps its own sensitivity and limits.
public sealed class KeyboardZoom
{
    const float HoldDelay = .2f, TicksPerSecond = 8f;
    int lastFrame = -1;
    float heldSeconds;

    public bool TryRead(VisualElement view, out float deltaY)
    {
        deltaY = 0;
        var keys = Keyboard.current;
        if (keys == null) return false;
        bool zoomIn = keys.rKey.isPressed || keys.rKey.wasPressedThisFrame;
        bool zoomOut = keys.fKey.isPressed || keys.fKey.wasPressedThisFrame;
        if (zoomIn == zoomOut || !ViewKeys.CanRead(view, keys)) return false;

        // Only a fresh press can start zooming after typing or closing a dialog.
        bool pressed = (zoomIn ? keys.rKey : keys.fKey).wasPressedThisFrame;
        if (!pressed && lastFrame != Time.frameCount - 1) return false;
        lastFrame = Time.frameCount;
        float step = (zoomIn ? -1 : 1) * WheelEvent.scrollDeltaPerTick;
        if (pressed)
        {
            heldSeconds = 0;
            deltaY = step;
            return true;
        }

        float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);
        heldSeconds += dt;
        if (heldSeconds <= HoldDelay) return false;
        deltaY = step * TicksPerSecond * Mathf.Min(dt, heldSeconds - HoldDelay);
        return true;
    }
}
