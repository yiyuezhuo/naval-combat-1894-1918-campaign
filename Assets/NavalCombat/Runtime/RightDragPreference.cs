using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public static class RightDragPreference
{
    const string Key = "Naval.RightDragAsMiddle";
    static bool? enabled;

    public static bool Enabled
    {
        get => enabled ??= PlayerPrefs.GetInt(Key, 0) != 0;
        set
        {
            if (Enabled == value) return;
            enabled = value;
            PlayerPrefs.SetInt(Key, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    public static Toggle CreateField(bool applyImmediately = true)
    {
        var field = new Toggle { name = "rightDragAsMiddle", value = Enabled };
        void Localize()
        {
            field.label = NavalText.Instance.Text("Ui.RightDragAsMiddle");
            field.tooltip = NavalText.Instance.Text("Ui.RightDragAsMiddle.Hint");
        }
        Localize();
        // Battle settings rebuild on language change and commit only on Apply.
        if (!applyImmediately) return field;
        field.RegisterValueChangedCallback(e => Enabled = e.newValue);
        field.RegisterCallback<AttachToPanelEvent>(_ => NavalText.Instance.LanguageChanged += Localize);
        field.RegisterCallback<DetachFromPanelEvent>(_ => NavalText.Instance.LanguageChanged -= Localize);
        return field;
    }
}
