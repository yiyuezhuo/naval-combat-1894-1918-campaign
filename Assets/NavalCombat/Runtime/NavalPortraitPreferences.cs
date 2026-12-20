using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed class NavalPortraitPreferences
{
    public static NavalPortraitPreferences Campaign { get; } = new("Naval.CampaignPortraitMode");
    public static NavalPortraitPreferences Scenario { get; } = new("Naval.ScenarioPortraitMode");

    readonly string key;
    NavalPortraitMode? current;
    public event Action Changed;

    NavalPortraitPreferences(string key) => this.key = key;

    public NavalPortraitMode Mode
    {
        get
        {
            if (current.HasValue) return current.Value;
            int saved = PlayerPrefs.GetInt(key, (int)NavalPortraitMode.PreferPhoto);
            current = saved >= 0 && saved <= (int)NavalPortraitMode.PreferPhoto
                ? (NavalPortraitMode)saved : NavalPortraitMode.PreferPhoto;
            return current.Value;
        }
        set
        {
            if ((uint)value > (uint)NavalPortraitMode.PreferPhoto || value == Mode) return;
            current = value;
            PlayerPrefs.SetInt(key, (int)value);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }

    public bool PrefersPhoto => Mode is NavalPortraitMode.Photo or NavalPortraitMode.PreferPhoto;

    public DropdownField CreateField(string name, string labelKey = "Source")
    {
        var field = new DropdownField { name = name };
        void Select() => field.SetValueWithoutNotify(field.choices[(int)Mode]);
        void Localize()
        {
            string T(string key) => NavalText.Instance.Text("Ui.Portrait." + key);
            field.choices = new() { T("PreferModel"), T("Photo"), T("Model"), T("PreferPhoto") };
            if (labelKey != null) field.label = T(labelKey);
            field.tooltip = T("Source");
            Select();
        }
        Localize();
        field.RegisterValueChangedCallback(_ => Mode = (NavalPortraitMode)field.index);
        field.RegisterCallback<AttachToPanelEvent>(_ =>
        {
            Localize();
            Changed += Select;
            NavalText.Instance.LanguageChanged += Localize;
        });
        field.RegisterCallback<DetachFromPanelEvent>(_ =>
        {
            Changed -= Select;
            NavalText.Instance.LanguageChanged -= Localize;
        });
        return field;
    }
}
