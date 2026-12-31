using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

// A display preference only. Scenario moonlight and visibility stay independent.
public static class NightLightingPreference
{
    const string Key = "Naval.EnhanceNightLighting";

    public static bool Enabled
    {
        get => PlayerPrefs.GetInt(Key, 0) != 0;
        set
        {
            if (Enabled == value) return;
            PlayerPrefs.SetInt(Key, value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    public static Toggle CreateField(bool applyImmediately = true)
    {
        var field = new Toggle { name = "enhanceNightLighting", value = Enabled };
        void Localize()
        {
            field.label = NavalText.Instance.Text("Ui.EnhanceNightLighting");
            field.tooltip = NavalText.Instance.Text("Ui.EnhanceNightLighting.Hint");
        }
        Localize();
        if (!applyImmediately) return field;
        field.RegisterValueChangedCallback(e => Enabled = e.newValue);
        field.RegisterCallback<AttachToPanelEvent>(_ => NavalText.Instance.LanguageChanged += Localize);
        field.RegisterCallback<DetachFromPanelEvent>(_ => NavalText.Instance.LanguageChanged -= Localize);
        return field;
    }
}
