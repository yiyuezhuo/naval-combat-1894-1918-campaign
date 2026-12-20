using CoreUtils;
using UnityEngine;
using FontAsset = UnityEngine.TextCore.Text.FontAsset;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class ShipyardController
{
    public static string S(string key,params object[] args)=>NavalText.Instance.Text("Ui.Shipyard."+key,args);
    static string EnumLabel(Enum value)
    {
        var key=value.GetType().Name+"."+value;var text=NavalText.Instance.Get(key);
        return text==key?value.ToString():text;
    }
    static string DisplayName(GlobalString value)=>NavalCombat.Avalonia.Resources.NavalDisplayNames.Global(value);

    // Read names without registering historical ships in the active tactical or campaign state.
    static readonly Lazy<ILookup<string, GlobalString>> HistoricalShips = new(() =>
    {
        var path = ContentFiles.Current.Resolve("NavalCombat/NamedShips.xml");
        var ships = File.Exists(path)
            ? YYZ.XmlUtils.FromXML<List<NavalCombatCore.NamedShip>>(File.ReadAllText(path))
            : new List<NavalCombatCore.NamedShip>();
        return ships.Where(s => !string.IsNullOrEmpty(s.shipClassObjectId) && s.name != null)
            .ToLookup(s => s.shipClassObjectId, s => s.name);
    });

    public static bool MatchesClassName(NavalCombatCore.ShipClass ship, string catalogId, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        bool Contains(string text) => text != null && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        bool Matches(GlobalString name) => Contains(name.english) || Contains(name.japanese)
            || Contains(name.chineseSimplified) || Contains(name.chineseTraditional);
        return Matches(ship.name) || HistoricalShips.Value[catalogId].Any(Matches);
    }
    static string FieldLabel(string field)=>S("Field."+field);

    void ApplyFont()
    {
        foreach(var name in new[]{"NotoSans-Regular","NotoSansJP-Regular","NotoSansSC-Regular","NotoSansTC-Regular"})
            if(!fonts.ContainsKey(name)&&Resources.Load<Font>("Naval/Fonts/"+name) is Font source)
                fonts[name]=FontAsset.CreateFontAsset(source);
        var primary=fonts[NavalText.Instance.Culture switch {"ja-JP"=>"NotoSansJP-Regular","zh-CN"=>"NotoSansSC-Regular","zh-TW"=>"NotoSansTC-Regular",_=>"NotoSans-Regular"}];
        textSettings.defaultFontAsset=primary;textSettings.fallbackFontAssets=fonts.Values.Where(f=>f!=primary).ToList();
        root.style.unityFontDefinition=FontDefinition.FromSDFFont(primary);
    }
    void Localize()
    {
        ApplyFont();
        if(root.Q<Button>("yardMainMenu") is Button back) back.text=MenuNavigation.ReturnLabel;
        foreach(var (id,key) in new[]{("yardTitle","Title"),("saveClass","Save"),("saveAs","SaveAs"),("newClass","New"),("openClass","OpenClass"),("addGrid","AddGrid"),("addExact","AddExact"),("stopPlacement","StopPlacement"),("resetView","ResetView"),("topView","TopView")})
            Q<TextElement>(id).text=S(key);
        Q<Toggle>("symmetric").label=S("Symmetric");
        var language=Q<DropdownField>("yardLanguage");language.label=S("Language");
        language.SetValueWithoutNotify(language.choices[Array.IndexOf(NavalText.Cultures,NavalText.Instance.Culture)]);
        foreach(var tab in Q<TabView>("parameterTabs").Query<Tab>().ToList())tab.label=S("Tab."+tab.name);
        Q<Label>("status").text=Editing.Dirty?S("Unsaved"):"";
        Build();
    }
    void Names(VisualElement p,GlobalString value,bool multiline=false)
    {
        var row=Row(p);row.AddToClassList("yard-name-row");
        var label=new Label(S(multiline?"Remarks":"Name"));label.AddToClassList("yard-name-label");row.Add(label);
        var display=new Label{name=multiline?"remarksValue":"nameValue"};display.AddToClassList("yard-name-value");row.Add(display);
        if(multiline)display.AddToClassList("yard-remarks");
        refresh.Add(()=>display.text=multiline?NavalCombat.Avalonia.Resources.NavalDisplayNames.Text(value)??S("Empty"):DisplayName(value));
        Button(row,S("Set"),()=>
        {
            var draft=value.Clone();var body=Dialog(S(multiline?"SetRemarks":"SetName"));LanguageFields(body,draft,multiline);
            ActionButton(S("Confirm"),()=>
            {
                value.english=draft.english;value.japanese=draft.japanese;value.chineseSimplified=draft.chineseSimplified;value.chineseTraditional=draft.chineseTraditional;
                Close();Changed();
            },"dialogConfirm");
            ActionButton(S("Cancel"),Close,"dialogCancel");
        },multiline?"setRemarks":"setName");
    }
    void LanguageFields(VisualElement parent,GlobalString draft,bool multiline)
    {
        var scroll=new ScrollView();scroll.AddToClassList("yard-language-fields");parent.Add(scroll);
        foreach(var (fieldName,label,fontName) in new[]{("english","English","NotoSans-Regular"),("japanese","日本語","NotoSansJP-Regular"),("chineseSimplified","简体中文","NotoSansSC-Regular"),("chineseTraditional","繁體中文","NotoSansTC-Regular")})
        {
            var field=typeof(GlobalString).GetField(fieldName);
            var input=new TextField(label){name=fieldName,value=(string)field.GetValue(draft)??"",multiline=multiline};input.AddToClassList("yard-field");
            if(multiline)input.AddToClassList("yard-language-remarks");
            input.style.unityFontDefinition=FontDefinition.FromSDFFont(fonts[fontName]);
            input.RegisterValueChangedCallback(e=>field.SetValue(draft,e.newValue));scroll.Add(input);
        }
    }
}
}
