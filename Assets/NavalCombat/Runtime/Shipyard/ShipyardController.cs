using CoreUtils;
using NavalCombat.Application.Editing;
using NavalCombat.Avalonia.ViewModels;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.TextCore.Text;

namespace NavalCombat.Unity
{
[RequireComponent(typeof(UIDocument))]
public sealed partial class ShipyardController : MonoBehaviour
{
    public ShipClassEditing Editing {get;}=new();
    public ShipClassFile Catalog {get;private set;}
    public string LastError {get;private set;}
    public bool Ready {get;private set;}
    VisualElement root;
    ShipyardPreview preview;
    BatteryRecord battery;
    RapidFireBatteryRecord rapid;
    bool torpedo,refreshing;
    string page="General";
    readonly List<Action> refresh=new();
    readonly Dictionary<string,ScrollView> pages=new();
    PanelSettings settings;
    PanelTextSettings textSettings;
    readonly Dictionary<string,FontAsset> fonts=new();
    readonly List<UnityEngine.Object> resources=new();
    ShipClass Ship=>Editing.Ship;
    T Q<T>(string name)where T:VisualElement=>root.Q<T>(name);
    ShipClass inspectionSource;
    string inspectionCatalogId;
    internal int InspectionYear { get; private set; }
    internal Country InspectionCountry { get; private set; }
    Action exitInspection;
    float inspectionOrder;
    bool Inspecting => inspectionSource != null;

    // The additive scene supplies its own document and preview. Configure before Start.
    public void Inspect(ShipClass design, float sortingOrder, Action close, string catalogId = null,
        int year = 0, Country country = Country.General)
    {
        inspectionSource = design;
        inspectionCatalogId = catalogId;
        InspectionYear = year;
        InspectionCountry = country;
        inspectionOrder = sortingOrder;
        exitInspection = close;
    }
    void Start()
    {
        try
        {
            var doc=GetComponent<UIDocument>();settings=Instantiate(doc.panelSettings);
            if(Inspecting) settings.sortingOrder=inspectionOrder;
            doc.panelSettings=settings;
            root=doc.rootVisualElement;
            GameUiTheme.AttachDropdowns(root);
            NavalHostServices.InitializeLanguage();
            if(!Inspecting)
            {
                GameMusic.EnterStrategy();
                NavalHostServices.Configure();
            }
            textSettings=ScriptableObject.CreateInstance<PanelTextSettings>();settings.textSettings=textSettings;
            ApplyFont();
            if(Inspecting) Editing.Open(inspectionSource); // Open makes a deep copy.
            else
            {
                Catalog=new ShipClassFile(Path.Combine(UnityEngine.Application.streamingAssetsPath,"NavalCombat","ShipClasses.xml"));
                if(Catalog.Classes.Count>0)Editing.Open(Catalog.Classes[0]);else Editing.New();
            }
            preview=gameObject.AddComponent<ShipyardPreview>();preview.Initialize(this,Q<Image>("shipViewport"),Q<Image>("shipPlan"));
            if(Inspecting)
            {
                var toolbar=Q<Button>("saveClass").parent;
                foreach(var b in toolbar.Query<Button>().ToList()) b.style.display=DisplayStyle.None;
                toolbar.Add(new Button(exitInspection){text="Return to campaign",name="exitInspection"});
            }
            else
            {
                Bind("saveClass",Save);Bind("saveAs",SaveAs);Bind("newClass",()=>Guard(()=>{Editing.New();battery=null;rapid=null;structureId=null;preview.StopPlacement();Build();}));
                Bind("openClass",()=>Guard(OpenPicker));
                if(MenuNavigation.Entry==MenuNavigation.Shipyard)
                    Q<Button>("saveClass").parent.Add(new Button(()=>Guard(MenuNavigation.Return)){name="yardMainMenu"});
                Bind("addGrid",()=>preview.BeginPlacement(false));Bind("addExact",()=>preview.BeginPlacement(true));
            }
            Bind("stopPlacement",()=>preview.StopPlacement());Bind("resetView",()=>preview.ResetView());Bind("topView",()=>preview.TopView());
            Q<Button>("topView").parent.Add(NavalPaintPreferences.CreateField());
            NavalPaintPreferences.Changed+=preview.RequestRefresh;
            var tabs=Q<TabView>("parameterTabs");
            foreach(var name in new[]{"General","Armor","Battery","Rapid","Torpedo","Remarks","Appearance","Weight"})
            {
                var tab=new Tab(S("Tab."+name));tab.name=name;var scroll=new ScrollView();scroll.AddToClassList("yard-scroll");tab.Add(scroll);tabs.Add(tab);pages[name]=scroll;
            }
            tabs.activeTabChanged+=(_,next)=>{page=next.name;battery=null;rapid=null;structureId=null;torpedo=page=="Torpedo";preview.StopPlacement();Build();};
            var language=Q<DropdownField>("yardLanguage");language.choices=new(){"English","日本語","简体中文","繁體中文"};
            language.SetValueWithoutNotify(language.choices[Array.IndexOf(NavalText.Cultures,NavalText.Instance.Culture)]);
            language.RegisterValueChangedCallback(e=>
            {
                if(e.target!=language||e.newValue!=language.value)return;
                var index=language.choices.IndexOf(e.newValue);
                if(index>=0&&NavalText.Instance.Culture!=NavalText.Cultures[index])NavalText.Instance.SetLanguage(NavalText.Cultures[index]);
            });
            NavalText.Instance.LanguageChanged+=Localize;
            Localize();Ready=true;
        }
        catch(Exception e){LastError=e.ToString();Debug.LogException(e);if(root!=null)Q<Label>("status").text=e.Message;}
    }
    void OnDestroy()
    {
        foreach(var item in resources)if(item!=null)Destroy(item);
        NavalText.Instance.LanguageChanged-=Localize;
        if(preview!=null)NavalPaintPreferences.Changed-=preview.RequestRefresh;
        foreach(var font in fonts.Values)if(font!=null)Destroy(font);if(textSettings!=null)Destroy(textSettings);if(settings!=null)Destroy(settings);
    }
    void Bind(string name,Action action)=>Q<Button>(name).clicked+=()=>Safe(action);
    public void Safe(Action action){try{action();}catch(Exception e){LastError=e.ToString();Q<Label>("status").text=e.Message;Q<Label>("modalError").text=e.Message;Debug.LogException(e);}}
    public bool Modal=>!Q<VisualElement>("modal").ClassListContains("yard-hidden");
    public bool MountEditing=>battery!=null||torpedo;
    public bool Symmetric=>Q<Toggle>("symmetric").value;
    public BatteryRecord ActiveBattery=>battery;
    public bool ActiveMount(MountRecord m)=>torpedo?m is TorpedoMountRecord:battery?.mountLocationRecords.Contains(m as GunMountRecord)==true;
    public void ActivateMount(MountRecord mount)
    {
        if(Modal)return;
        if(ActiveMount(mount)){EditMount(mount);return;}
        var nextBattery=Editing.Battery(mount);
        if(nextBattery==null&&!Ship.torpedoSector.mountLocationRecords.Contains(mount as TorpedoMountRecord))return;
        preview.StopPlacement();
        var nextPage=nextBattery==null?"Torpedo":"Battery";
        var tabs=Q<TabView>("parameterTabs");
        tabs.selectedTabIndex=tabs.Query<Tab>().ToList().FindIndex(tab=>tab.name==nextPage);
        page=nextPage;battery=nextBattery;rapid=null;structureId=null;torpedo=nextBattery==null;
        Build();
    }
    public void Hint(string text)=>Q<Label>("viewHint").text=text;
    internal void ShowLayoutWarnings(List<string> warnings)
    {
        Q<ScrollView>("layoutWarnings").EnableInClassList("yard-hidden",warnings.Count==0);
        Q<Label>("layoutWarningText").text=string.Join("\n",warnings);
    }
    public void Changed()
    {
        if(refreshing)return;
        Safe(()=>{if(ActiveStructure is {} s)Editing.StructureChanged(s);else Editing.Changed();Refresh();preview.RequestRefresh();Q<Label>("status").text=Editing.CalculationIssues.Count>0?string.Join(" · ",Editing.CalculationIssues):S("Unsaved");});
    }
    void Refresh()
    {
        refreshing=true;
        try
        {
            foreach(var update in refresh)update();
            Q<Label>("classTitle").text=DisplayName(Ship.name)+(Editing.Dirty?" *":"");
        }
        finally{refreshing=false;}
    }
    void Build()
    {
        if(!MountEditing&&ActiveStructureId==null)preview.StopPlacement();
        refresh.Clear();foreach(var p in pages.Values)p.Clear();
        var body=pages[page];
        switch(page)
        {
            case "General":General(body);break;
            case "Armor":Armor(body);break;
            case "Battery":Batteries(body);break;
            case "Rapid":Rapid(body);break;
            case "Torpedo":Torpedoes(body);break;
            case "Remarks":Remarks(body);break;
            case "Appearance":Appearance(body);break;
            case "Weight":Weights(body);break;
        }
        Q<VisualElement>("mountTools").EnableInClassList("yard-hidden",Inspecting||!MountEditing);
        Refresh();preview.RequestRefresh();
        if(Inspecting)
        {
            foreach(var field in body.Query(className:"unity-base-field").ToList())
                if(field.name!="hideFittings" && !field.ClassListContains("unity-foldout__toggle")) field.SetEnabled(false);
            Q<Label>("status").text="Read-only ship class";
        }
    }
    void General(VisualElement p)
    {
        Names(p,Ship.name);
        var members = HistoricalShips.Value[inspectionCatalogId ?? Ship.objectId]
            .Select(DisplayName).Distinct().ToArray();
        if (members.Length > 0)
        {
            var label = new Label(S("HistoricalShips") + " · " + string.Join(", ", members));
            label.style.whiteSpace = WhiteSpace.Normal;
            p.Add(label);
        }
        EnumField(p,S("ShipType"),Ship.type,v=>Ship.type=v);
        EnumField(p,S("ExtraType"),Ship.extraShipType,v=>Ship.extraShipType=v);
        Number(p,S("Year"),()=>Ship.referenceYear,v=>Ship.referenceYear=(int)v,integer:true);
        Number(p,S("Displacement"),()=>Ship.displacementTons,v=>Ship.displacementTons=v,id:"displacementTons");
        Number(p,S("Length"),()=>Ship.lengthFoot,v=>Ship.lengthFoot=v,"lengthFoot");
        Number(p,S("Beam"),()=>Ship.beamFoot,v=>Ship.beamFoot=v,"beamFoot");
        Number(p,S("Draft"),()=>Ship.draftFoot,v=>Ship.draftFoot=v,"draftFoot");
        Number(p,S("Speed"),()=>Ship.speedKnots,v=>Ship.speedKnots=v);
        ScalarCurve(p,S("Engine"),"engine",()=>Ship.speedKnotsEngineRoomsLevels,v=>Ship.speedKnotsEngineRoomsLevels=v);
        ScalarCurve(p,S("Propulsion"),"propulsion",()=>Ship.speedKnotsPropulsionShaftLevels,v=>Ship.speedKnotsPropulsionShaftLevels=v);
        ScalarCurve(p,S("Boiler"),"boiler",()=>Ship.speedKnotsBoilerRooms,v=>Ship.speedKnotsBoilerRooms=v);
        Curve(p,S("Acceleration"),"acceleration",()=>Ship.speedIncreaseRecord,v=>Ship.speedIncreaseRecord=v,
            new[]{("thresholdSpeedKnots",S("SpeedAxis")),("increaseSpeedKnots",S("GainAxis"))},r=>Lines(S("Gain"),r.Select(x=>new Vector2((float)x.thresholdSpeedKnots,(float)x.increaseSpeedKnots))),true);
        Number(p,S("Complement"),()=>Ship.complementMen,v=>Ship.complementMen=(int)v,"complementMen",true);
        Number(p,S("DamagePoints"),()=>Ship.damagePoint,v=>Ship.damagePoint=v,"damagePoint");
        Number(p,S("DamageControl"),()=>Ship.damageControlRatingUnmodified,v=>Ship.damageControlRatingUnmodified=(int)v,"damageControlRatingUnmodified",true);
        Number(p,S("TargetSize"),()=>Ship.targetSizeModifier,v=>Ship.targetSizeModifier=(int)v,"targetSizeModifier",true,true);
        EnumField(p,S("Ram"),Ship.ram,v=>Ship.ram=v);
    }
    void Armor(VisualElement p)
    {
        ReferenceField(p,S("ArmorType"),Ship.armorRating.armorType,v=>Ship.armorRating.armorType=v,
            "ArmorTypeHelpButton","ArmorHelp.Title",()=>ShipClassHelp.Armor(Ship.armorRating.armorType));
        var table=new VisualElement{name="armorTable"};table.AddToClassList("yard-armor-table");p.Add(table);
        var header=Row(table);header.AddToClassList("yard-armor-header");
        foreach(var (text,css) in new[]{(S("ArmorLocation"),"yard-armor-location"),(S("ActualArmor"),"yard-armor-value"),(S("EffectiveArmor"),"yard-armor-value"),(S("Automatic"),"yard-armor-auto")})
        {var label=new Label(text);label.AddToClassList(css);header.Add(label);}
        foreach(ArmorLocation loc in Enum.GetValues(typeof(ArmorLocation)))
        {
            if(loc==ArmorLocation.Ineffective)continue;
            var record=Ship.armorRating.GetRecord(loc);var key="armor:"+loc;
            var row=Row(table);row.AddToClassList("yard-armor-row");
            var label=new Label(EnumLabel(loc));label.AddToClassList("yard-armor-location");row.Add(label);
            var actual=new DoubleField{name="actualArmor"+loc,value=record.actualInch,isDelayed=true};actual.AddToClassList("yard-armor-value");row.Add(actual);
            var effective=new DoubleField{name="effectiveArmor"+loc,value=record.effectInch,isDelayed=true};effective.AddToClassList("yard-armor-value");row.Add(effective);
            void Change(DoubleField input,double v,Action<double> set,double old)
            {if(refreshing)return;if(!double.IsFinite(v)||v<0){input.SetValueWithoutNotify(old);Q<Label>("status").text=S("NonnegativeNumber");return;}set(v);Changed();}
            actual.RegisterValueChangedCallback(e=>Change(actual,e.newValue,v=>record.actualInch=v,record.actualInch));
            effective.RegisterValueChangedCallback(e=>Change(effective,e.newValue,v=>record.effectInch=v,record.effectInch));
            Auto(row,key,true);
            refresh.Add(()=>{actual.SetValueWithoutNotify(record.actualInch);effective.SetValueWithoutNotify(record.effectInch);effective.SetEnabled(!Editing.Automatic(key));});
        }
    }
    void Batteries(VisualElement p)
    {
        if(battery==null)
        {
            Button(p,S("AddBattery"),()=>{battery=Editing.AddBattery();Build();},"addBattery");
            foreach(var b in Ship.batteryRecords.ToArray())
            {
                var row=Row(p);Button(row,S("BatterySummary",DisplayName(b.name),b.shellSizeInch,b.mountLocationRecords.Count),()=>{battery=b;Build();},browse:true);
                Button(row,S("Delete"),()=>Confirm(S("DeleteBatteryConfirm"),()=>{Editing.DeleteBattery(b);Build();}));
            }
            return;
        }
        var bty=battery;Button(p,S("BackBattery"),()=>{battery=null;preview.StopPlacement();Build();},"backBattery",true);Names(p,bty.name);
        Number(p,S("Caliber"),()=>bty.shellSizeInch,v=>bty.shellSizeInch=v);
        Number(p,S("ShellWeight"),()=>bty.shellWeightPounds,v=>bty.shellWeightPounds=v);
        Number(p,S("MaximumRange"),()=>bty.rangeYards,v=>bty.rangeYards=v);
        Number(p,S("RateOfFire"),()=>bty.maxRateOfFireShootPerMin,v=>bty.maxRateOfFireShootPerMin=v);
        Number(p,S("DamageRating"),()=>bty.damageRating,v=>bty.damageRating=v,ShipClassEditing.Key(bty,"damage"));
        Number(p,S("Ammunition"),()=>bty.ammunitionCapacity,v=>bty.ammunitionCapacity=(int)v,integer:true);
        Number(p,S("FireControlPositions"),()=>bty.fireControlPositions,v=>bty.fireControlPositions=(int)v,integer:true);
        var f=bty.fireControlType;
        var codeField=ReferenceField(p,S("FireControlCode"),f.code,v=>{f.code=v;f.SyncStatesByCode();Build();},
            "FireControlCodeHelpButton","FireControlCodeHelp.Title",()=>ShipClassHelp.Weapon(DossierSnapshotFactory.FireControlHelp(bty)));
        refresh.Add(()=>codeField.SetValueWithoutNotify(f.code));
        EnumField(p,S("FireControlRole"),f.role,v=>f.role=v);EnumField(p,S("FireControlEra"),f.era,v=>f.era=v);
        var detail=new Foldout {text=S("FireControlDetail"),value=false};p.Add(detail);
        foreach(var field in typeof(FireControlSystem).GetFields().Where(x=>x.FieldType.IsEnum && x.Name!="code" && x.Name!="role" && x.Name!="era"))
            ObjectField(detail,FieldLabel(field.Name),f,field,()=>{f.SyncCodeByStates();Changed();});
        TableButton(p,S("FireControlTable"),ShipClassEditing.Key(bty,"fireControl"),()=>bty.fireControlTableRecords,v=>bty.fireControlTableRecords=v,Fields<FireControlTableRecord>());
        Toggle(p,S("Radar"),bty.hasFireControlRadar,v=>bty.hasFireControlRadar=v);
        Number(p,S("RadarModifier"),()=>bty.fireControlRadarModifier,v=>bty.fireControlRadarModifier=v,signed:true);
        EnumField(p,S("BaseAmmunition"),bty.penetrationTableBaseType,v=>bty.penetrationTableBaseType=v);
        Curve(p,S("Penetration"),ShipClassEditing.Key(bty,"penetration"),()=>bty.penetrationTableRecords,v=>bty.penetrationTableRecords=v,
            new[]{("distanceYards",S("RangeAxis")),("rateOfFire",S("Rounds")),("rangeBand",S("RangeBand")),("verticalPenetrationInchs",S("VerticalArmor")),("horizontalPenetrationInchs",S("HorizontalArmor"))},PenetrationLines,true);
        var optional=new Foldout{text=S("Optional"),value=false};p.Add(optional);
        Number(optional,S("BarrelCalibers"),()=>bty.barrelLengthCalibers,v=>bty.barrelLengthCalibers=v);
        Button(optional,S("AdvancedBallistics"),()=>Ballistics(bty),browse:true);
        Section(p,S("MountPreviewHint"));
        foreach(var m in bty.mountLocationRecords)Button(p,S("MountSummary",m.mountLocationAcronym,m.barrels,m.SummaryArcs()),()=>EditMount(m),browse:true);
    }
    void Rapid(VisualElement p)
    {
        if(rapid!=null&&!Ship.rapidFireBatteryRecords.Contains(rapid))rapid=null;
        if(rapid==null)
        {
            Button(p,S("AddRapid"),()=>
            {
                rapid=new(){name=new(){english="Rapid battery"},maxRangeYards=4000,effectiveRangeYards=2000,damageFactor=8,barrelsLevelPort=new(){2,1},barrelsLevelStarboard=new(){2,1},fireControlRecords=new(){new(){fireControlMaxRange=4,fireControlEffectiveRange=6},new(){fireControlMaxRange=3,fireControlEffectiveRange=5}}};
                Ship.rapidFireBatteryRecords.Add(rapid);Changed();Build();
            },"addRapid");
            foreach(var item in Ship.rapidFireBatteryRecords.ToArray())
            {
                var row=Row(p);var open=Button(row,DisplayName(item.name),()=>{rapid=item;Build();},browse:true);open.AddToClassList("yard-grow");open.name="openRapid";
                Button(row,S("Delete"),()=>Confirm(S("DeleteRapidConfirm"),()=>{Ship.rapidFireBatteryRecords.Remove(item);Changed();Build();}));
            }
            return;
        }
        var r=rapid;Button(p,S("BackRapid"),()=>{rapid=null;Build();},"backRapid",true);Names(p,r.name);
        Number(p,S("MaximumRange"),()=>r.maxRangeYards,v=>r.maxRangeYards=v);
        Number(p,S("EffectiveRange"),()=>r.effectiveRangeYards,v=>r.effectiveRangeYards=v);
        Number(p,S("DamageFactor"),()=>r.damageFactor,v=>r.damageFactor=v);
        ScalarTable(p,S("PortBarrels"),()=>r.barrelsLevelPort.Select(x=>(double)x).ToList(),v=>r.barrelsLevelPort=v.Select(x=>(int)x).ToList(),true);
        ScalarTable(p,S("StarboardBarrels"),()=>r.barrelsLevelStarboard.Select(x=>(double)x).ToList(),v=>r.barrelsLevelStarboard=v.Select(x=>(int)x).ToList(),true);
        TableButton(p,S("FireControlTable"),null,()=>r.fireControlRecords,v=>r.fireControlRecords=v,Fields<RapidFireBatteryFireControlLevelRecord>());
    }
    void Torpedoes(VisualElement p)
    {
        var t=Ship.torpedoSector;Names(p,t.name);
        Number(p,S("Ammunition"),()=>t.ammunitionCapacity,v=>t.ammunitionCapacity=(int)v,integer:true);
        ReferenceField(p,NavalText.Instance.Text("Ui.Shell.DamageClass"),t.damageClass,v=>t.damageClass=v,
            "TorpedoDamageClassHelpButton","TorpedoDamageClassHelp.Title",()=>ShipClassHelp.Weapon(DossierSnapshotFactory.TorpedoHelp(t.damageClass)));
        EnumField(p,S("Pistol"),t.pistolType,v=>t.pistolType=v);
        Number(p,S("Dud"),()=>t.dudProbability,v=>t.dudProbability=Math.Clamp(v,0,1));
        TableButton(p,S("TorpedoTable"),null,()=>t.torpedoSettings,v=>t.torpedoSettings=v,new[]{("rangeYards",S("TorpedoRange")),("speedKnots",S("SpeedAxis"))});
        Section(p,S("TorpedoPreviewHint"));
        foreach(var m in t.mountLocationRecords)Button(p,S("TorpedoMountSummary",m.mountLocationAcronym,m.barrels),()=>EditMount(m),browse:true);
    }
    public MountRecord Place(MountLocation location,bool exact,Vector3 position)
    {
        var m=exact?Editing.AddExactMount(torpedo?null:battery,position.x,position.z,position.y,Symmetric):Editing.AddMount(torpedo?null:battery,location,Symmetric);
        Changed();return m;
    }
    void Save()
    {
        var errors=Editing.Validate();if(errors.Count>0){Q<Label>("status").text=string.Join(" · ",errors);return;}
        Catalog.Save(Ship);Editing.Saved();Refresh();Q<Label>("status").text=S("Saved");
    }
    void SaveAs()
    {
        var body=Dialog(S("SaveAsTitle"));var draft=Ship.name.Clone();draft.english+=" copy";LanguageFields(body,draft,false);
        ActionButton(S("SaveAs"),()=>
        {
            if(string.IsNullOrWhiteSpace(draft.english))throw new ArgumentException(S("EnglishNameRequired"));
            var errors=Editing.Validate();if(errors.Count>0)throw new ArgumentException(string.Join(" · ",errors));
            var copy=Editing.Duplicate(draft.english);copy.name=draft;Catalog.Save(copy);Editing.Open(copy);Close();battery=null;rapid=null;structureId=null;preview.StopPlacement();Build();
        },"dialogSaveAs");
        ActionButton(S("Cancel"),Close,"dialogCancel");
    }
    void Guard(Action next)
    {
        if(!Editing.Dirty){next();return;}
        Dialog(S("UnsavedTitle"));
        ActionButton(S("SaveContinue"),()=>{Save();if(!Editing.Dirty){Close();next();}});
        ActionButton(S("Discard"),()=>{Close();next();});ActionButton(S("Cancel"),Close);
    }
    void OpenPicker()
    {
        var list=AddClassPicker(Dialog(S("SelectClass")),Catalog.Classes);
        void Open(){if(list.selectedItem is ShipClass value){Editing.Open(value);battery=null;rapid=null;structureId=null;preview.StopPlacement();Close();Build();}}
        list.itemsChosen+=_=>Open();ActionButton(S("Open"),Open);ActionButton(S("Cancel"),Close);
    }

    // The appearance preview supplies only classes with a usable bridge.
    public static ListView AddClassPicker(VisualElement parent, List<ShipClass> classes, ShipClass current=null)
    {
        var search=new TextField(S("Search")) {name="classSearch"};
        parent.Add(search);
        var states=(AppearanceReviewStatus[])Enum.GetValues(typeof(AppearanceReviewStatus));
        var options=new List<string>{S("Review.All")};
        options.AddRange(states.Select(state=>S("Review."+state)));
        var review=new PopupField<string>(S("Review.Filter"),options,0) {name="classReview"};
        parent.Add(review);
        var list=new ListView {name="classList",fixedItemHeight=34,selectionType=SelectionType.Single};
        list.AddToClassList("yard-list");
        list.makeItem=()=>new Label();
        list.makeNoneElement=()=>new Label(S("NoMatchingClasses"));
        list.bindItem=(e,i)=>
        {
            var item=(ShipClass)list.itemsSource[i];
            var label=(Label)e;
            label.text=$"{DisplayName(item.name)} · {EnumLabel(item.type)} · {item.referenceYear} · {S("Review."+item.AppearanceStatus)}";
            label.tooltip=label.text;
        };
        parent.Add(list);
        void Filter()
        {
            var query=search.value?.Trim() ?? "";
            var selected=list.selectedItem as ShipClass ?? current;
            var values=classes.Where(s=>review.index<=0 || s.AppearanceStatus==states[review.index-1])
                .Where(s=>MatchesClassName(s,s.objectId,query) ||
                    $"{EnumLabel(s.type)} {s.type} {s.referenceYear}".IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            list.ClearSelection();
            list.itemsSource=values;
            int index=selected==null ? -1 : values.IndexOf(selected);
            if(index<0 && values.Count==1) index=0;
            if(index>=0) list.selectedIndex=index;
            if(values.Count>0) list.schedule.Execute(()=>list.ScrollToItem(Math.Max(0,list.selectedIndex)));
        }
        review.RegisterValueChangedCallback(_=>Filter());
        search.RegisterValueChangedCallback(_=>Filter());
        Filter();
        search.Focus();
        return list;
    }
    VisualElement Dialog(string title,bool reference=false)
    {
        preview?.Suspend();Q<Label>("modalTitle").text=title;Q<VisualElement>("modalBody").Clear();Q<VisualElement>("modalActions").Clear();Q<Label>("modalError").text="";
        Q<VisualElement>("modalBody").parent.EnableInClassList("yard-reference-dialog",reference);
        if(Inspecting||reference)
            Q<VisualElement>("modalActions").Add(new Button(Close){name="dialogClose",text=NavalText.Instance.Text("Ui.Shell.Close")});
        Q<VisualElement>("modal").RemoveFromClassList("yard-hidden");return Q<VisualElement>("modalBody");
    }
    void Close()=>Q<VisualElement>("modal").AddToClassList("yard-hidden");
    void ActionButton(string label,Action action,string id=null)=>Button(Q<VisualElement>("modalActions"),label,action,id);
    void Confirm(string title,Action action){Dialog(title);ActionButton(S("Confirm"),()=>{Close();action();});ActionButton(S("Cancel"),Close);}
    Button Button(VisualElement p,string text,Action action,string id=null,bool browse=false)
    {
        var button=new Button {text=text,name=id};
        if(Inspecting&&!browse) return button;
        button.clicked+=()=>Safe(action);
        p.Add(button);
        return button;
    }
    static VisualElement Row(VisualElement p){var row=new VisualElement();row.AddToClassList("yard-row");p.Add(row);return row;}
    static void Section(VisualElement p,string text){var label=new Label(text);label.AddToClassList("yard-section");p.Add(label);}
    DoubleField Number(VisualElement p,string label,Func<double> get,Action<double> set,string key=null,bool integer=false,bool signed=false,string id=null)
    {
        var row=Row(p);var input=new DoubleField(label){value=get(),isDelayed=true};input.name=id??key??label;input.AddToClassList("yard-field");row.Add(input);
        input.RegisterValueChangedCallback(e=>{if(refreshing)return;if(!double.IsFinite(e.newValue)||!signed&&e.newValue<0){input.SetValueWithoutNotify(get());Q<Label>("status").text=S(signed?"ValidNumber":"NonnegativeNumber");return;}set(integer?Math.Round(e.newValue):e.newValue);Changed();});
        refresh.Add(()=>{input.SetValueWithoutNotify(get());input.SetEnabled(key==null||!Editing.Automatic(key));});
        if(key!=null)Auto(row,key);
        return input;
    }
    void Auto(VisualElement p,string key,bool compact=false)
    {
        var toggle=new Toggle(compact?"":S("Automatic")){name="auto:"+key,value=Editing.Automatic(key),tooltip=S("AutomaticHint")};toggle.AddToClassList(compact?"yard-armor-auto":"yard-auto");p.Add(toggle);
        toggle.RegisterValueChangedCallback(e=>{if(refreshing)return;Editing.SetAutomatic(key,e.newValue);Changed();});refresh.Add(()=>toggle.SetValueWithoutNotify(Editing.Automatic(key)));
    }
    PopupField<T> EnumField<T>(VisualElement p,string label,T value,Action<T> set)where T:struct,Enum
    {
        var field=new PopupField<T>(label,Enum.GetValues(typeof(T)).Cast<T>().ToList(),value,v=>EnumLabel((Enum)(object)v),v=>EnumLabel((Enum)(object)v));field.AddToClassList("yard-field");p.Add(field);
        field.RegisterValueChangedCallback(e=>{if(refreshing)return;set(e.newValue);Changed();});
        return field;
    }
    PopupField<T> ReferenceField<T>(VisualElement p,string label,T value,Action<T> set,
        string buttonName,string titleKey,Func<ShipClassHelp> build)where T:struct,Enum
    {
        var row=Row(p);
        var field=EnumField(row,label,value,set);
        field.AddToClassList("yard-reference-field");
        var help=Button(row,"?",()=>
        {
            var reference=build();
            Dialog(reference.Title,reference:true).Add(reference.Body);
            Q<Button>("dialogClose").Focus();
        },buttonName,browse:true);
        help.tooltip=NavalText.Instance.Text("Ui.Shell."+titleKey);
        help.AddToClassList("dossier-help-button");
        return field;
    }
    void Toggle(VisualElement p,string label,bool value,Action<bool> set)
    {var t=new Toggle(label){value=value};p.Add(t);t.RegisterValueChangedCallback(e=>{set(e.newValue);Changed();});}
}
}
