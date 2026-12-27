using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using NavalCombat.Application.Editing;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity.Editor
{
public static class ShipyardValidation
{
    public static async Task<string> Run()
    {
        var y=UnityEngine.Object.FindAnyObjectByType<ShipyardController>();
        if(y==null||!y.Ready)throw new Exception("Open ShipClassEditor in Play mode first.");
        var root=y.GetComponent<UIDocument>().rootVisualElement;var results=new List<string>();
        void Check(bool condition,string label){if(!condition)throw new Exception(label);results.Add(label);}
        void Call(string method,params object[] args)=>typeof(ShipyardController).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(y,args);
        void Click(Button b){if(b==null)throw new Exception("Button missing");b.Focus();using var e=NavigationSubmitEvent.GetPooled();b.SendEvent(e);}
        Button Text(VisualElement p,string text)=>p.Query<Button>().ToList().First(b=>b.text==text);
        var initialCulture=NavalText.Instance.Culture;var source=y.Catalog;var temp=Path.Combine(Path.GetTempPath(),"shipyard-validation-"+Guid.NewGuid()+".xml");
        File.WriteAllText(temp,YYZ.XmlUtils.ToXML(source.Classes));
        try
        {
            typeof(ShipyardController).GetProperty("Catalog").SetValue(y,new ShipClassFile(temp));
            var frame=Time.frameCount;await Task.Delay(120);Check(Time.frameCount>frame,"Play mode advances");
            var tabs=root.Q<TabView>("parameterTabs");
            async Task CheckHelp(string id,int rows,string selected)
            {
                var button=tabs.activeTab.Q<Button>(id);
                await Task.Delay(80);
                Check(button.worldBound.xMax<=tabs.activeTab.Q<ScrollView>().contentViewport.worldBound.xMax+1,
                    id+" stays inside the editor column");
                var before=YYZ.XmlUtils.ToXML(y.Editing.Ship);
                bool dirty=y.Editing.Dirty;
                Click(button);
                var body=root.Q<VisualElement>("modalBody");
                if(body.Q<TabView>() is {} helpTabs)helpTabs.selectedTabIndex=1;
                await Task.Delay(180);
                var table=body.Q<MultiColumnListView>();
                Check(y.Modal && table.itemsSource.Count==rows && table.selectedItem is string[] data && data[0]==selected &&
                    table.GetRootElementForIndex(table.selectedIndex)?.worldBound.Overlaps(table.Q<ScrollView>().contentViewport.worldBound)==true,
                    id+" shows the current selection");
                Click(root.Q<Button>("dialogClose"));
                Check(!y.Modal && tabs.activeTab.Q<Button>(id)==button && y.Editing.Dirty==dirty &&
                    YYZ.XmlUtils.ToXML(y.Editing.Ship)==before,id+" preserves the draft and returns to the field");
            }
            y.Editing.Open(source.Classes.First(s=>s.batteryRecords.Any(b=>FireControlTables.BuildFireControlFullCode(b)=="2R2")));
            tabs.activeTab=tabs.Q<Tab>("Armor");
            tabs.activeTab.Q<PopupField<ArmorType>>().value=ArmorType.CompoundHardSteelFacedWroughtIron;
            await CheckHelp("ArmorTypeHelpButton",32,NavalText.Instance.GetEnum(ArmorType.CompoundHardSteelFacedWroughtIron));
            tabs.activeTab=tabs.Q<Tab>("Battery");
            var secondary=y.Editing.Ship.batteryRecords.First(b=>FireControlTables.BuildFireControlFullCode(b)=="2R2");
            y.ActivateMount(secondary.mountLocationRecords.First());
            await CheckHelp("FireControlCodeHelpButton",65,"2R2");
            tabs.activeTab=tabs.Q<Tab>("Torpedo");
            tabs.activeTab.Q<PopupField<TorpedoDamageClass>>().value=TorpedoDamageClass.G;
            await CheckHelp("TorpedoDamageClassHelpButton",9,"G");
            y.Editing.Open(source.Classes[0]);
            tabs.selectedTabIndex=0;Click(root.Q<Button>("newClass"));await Task.Delay(150);
            Check(y.Editing.Dirty&&y.Editing.Automatic("lengthFoot"),"New class starts with automatic derived fields");
            Check(Camera.allCameras.Any(c=>c.enabled&&c.targetTexture==null&&c.cullingMask==0),"A screen camera renders the UI background without drawing the preview layer");
            var left=root.Q<VisualElement>("previewColumn");var right=root.Q<VisualElement>("editorColumn");
            Check(Math.Abs(left.layout.width/right.layout.width-2)<.15,"Preview and parameters use a 2:1 layout");
            Check(tabs.Q<VisualElement>(className:"unity-tab-view__previous-button").resolvedStyle.display==DisplayStyle.None,"Tabs have no overlapping scroll arrows");
            foreach(var culture in NavalText.Cultures)
            {
                NavalText.Instance.SetLanguage(culture);await Task.Delay(100);
                Check(NavalText.Instance.Culture==culture&&root.Q<Button>("saveClass").text==ShipyardController.S("Save"),culture+" localizes the toolbar");
                var paintField=root.Q<DropdownField>("shipPaint");
                var options=new[]{"Realistic","Early","Enhanced"}.Select(k=>NavalText.Instance.Text("Ui.ShipPaint."+k));
                Check(paintField.label==NavalText.Instance.Text("Ui.ShipPaint.Title")&&paintField.choices.SequenceEqual(options)
                    &&paintField.index==(int)NavalPaintPreferences.Mode,culture+" localizes all three paint modes and preserves the preference");
                var type=root.Query<PopupField<ShipType>>().ToList().First();
                Check(type.formatSelectedValueCallback(ShipType.Battleship)==NavalText.Instance.GetEnum(ShipType.Battleship),culture+" localizes enum labels without changing their values");
            }
            NavalText.Instance.SetLanguage("zh-CN");await Task.Delay(100);
            Check(root.Query<TextField>().ToList().Count==0,"Main form shows a compact name instead of four text inputs");
            var originalName=y.Editing.Ship.name.english;
            Click(root.Q<Button>("setName"));var nameBody=root.Q<VisualElement>("modalBody");
            Check(nameBody.Query<TextField>().ToList().Count==4,"Set opens all four language inputs");
            nameBody.Q<TextField>("english").value="Cancelled name";Click(root.Q<Button>("dialogCancel"));
            Check(y.Editing.Ship.name.english==originalName,"Cancel preserves the name in all languages");
            Click(root.Q<Button>("setName"));root.Q<VisualElement>("modalBody").Q<TextField>("chineseSimplified").value="验证舰级";Click(root.Q<Button>("dialogConfirm"));
            Check(root.Q<Label>("nameValue").text=="验证舰级"&&y.Editing.Ship.name.english==originalName,"Set commits the current-language name and preserves other translations");
            var engineChart=root.Q<ShipyardChart>("engine");await Task.Delay(80);
            var tick=engineChart.Query<Label>("xTick").ToList().First(t=>t.text=="1");
            var levels=y.Editing.Ship.speedKnotsEngineRoomsLevels;
            var chartPoint=engineChart.Project(new Vector2(1,(float)levels[1]),new Vector2(Math.Max(1,levels.Count-1),(float)levels.Max()));
            Check(Math.Abs(tick.layout.center.x-chartPoint.x)<1,"Engine level 1 tick is centered on the step at x=1");
            var viewPreview=y.GetComponent<ShipyardPreview>();viewPreview.TopView();await Task.Delay(80);
            var viewCamera=(Camera)typeof(ShipyardPreview).GetField("cameraView",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(viewPreview);
            var bow=viewCamera.WorldToViewportPoint(new Vector3(0,0,20));var stern=viewCamera.WorldToViewportPoint(new Vector3(0,0,-20));
            Check(viewCamera.orthographic&&bow.x>stern.x&&Math.Abs(bow.y-stern.y)<.001,"3D top view is orthographic and points bow-right like the plan");viewPreview.ResetView();
            tabs.selectedTabIndex=1;await Task.Delay(80);
            var armorTable=root.Q<VisualElement>("armorTable");
            Check(armorTable.Query<DoubleField>().ToList().Count==18,"Armor is a table with actual and effective values for nine locations");
            var actualArmor=root.Q<DoubleField>("actualArmorDeck");actualArmor.value=4;
            Check(root.Q<DoubleField>("effectiveArmorDeck").value==y.Editing.Ship.armorRating.GetRecord(ArmorLocation.Deck).effectInch,"Armor table refreshes the derived effective thickness");
            tabs.selectedTabIndex=3;Click(root.Q<Button>("addRapid"));await Task.Delay(80);
            Check(root.Q<Button>("backRapid")!=null&&root.Query<Foldout>().ToList().Count==0,"Rapid-fire battery opens a detail page without a foldout");
            Click(root.Q<Button>("setName"));root.Q<VisualElement>("modalBody").Q<TextField>("chineseSimplified").value="验证速射炮";Click(root.Q<Button>("dialogConfirm"));Click(root.Q<Button>("backRapid"));
            Check(root.Query<Button>("openRapid").ToList().Any(b=>b.text=="验证速射炮"),"Rapid-fire list displays the localized battery name");
            tabs.selectedTabIndex=0;await Task.Delay(80);
            var beam=root.Q<DoubleField>("beamFoot");
            var automatic=beam.parent.Q<Toggle>();automatic.value=false;beam.value=77;
            var displacement=root.Query<DoubleField>().ToList().First(f=>f.name=="displacementTons");displacement.value=20000;
            Check(y.Editing.Ship.beamFoot==77&&y.Editing.Ship.displacementTons==20000,"Native fields preserve custom beam during displacement changes");
            Click(Text(root,ShipyardController.S("OpenChart")));await Task.Delay(100);
            var modal=root.Q<VisualElement>("modalBody");var custom=modal.Q<Toggle>();custom.value=true;
            var speed=modal.Query<DoubleField>().ToList().First();speed.value=16;
            Click(Text(root.Q<VisualElement>("modalActions"),ShipyardController.S("Cancel")));
            Check(y.Editing.Automatic("engine"),"Cancelling chart dialog preserves automatic state");
            Click(Text(root,ShipyardController.S("OpenChart")));modal=root.Q<VisualElement>("modalBody");modal.Q<Toggle>().value=true;modal.Query<DoubleField>().ToList().First().value=16;
            Click(Text(root.Q<VisualElement>("modalActions"),ShipyardController.S("Confirm")));
            Check(!y.Editing.Automatic("engine")&&y.Editing.Ship.speedKnotsEngineRoomsLevels[0]==16,"Chart table applies values and override state");
            tabs.selectedTabIndex=2;await Task.Delay(80);Click(Text(root,ShipyardController.S("AddBattery")));await Task.Delay(200);
            Check(y.ActiveBattery!=null && y.MountEditing,"Battery details enable placement tools");
            var preview=y.GetComponent<ShipyardPreview>();
            var camera=(Camera)typeof(ShipyardPreview).GetField("cameraView",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(preview);
            var view=root.Q<Image>("shipViewport");
            Vector2 Panel(Vector3 p){var screen=camera.WorldToViewportPoint(p);return view.LocalToWorld(new Vector2(screen.x*view.contentRect.width,(1-screen.y)*view.contentRect.height));}
            void Down(Vector2 p){using var e=PointerDownEvent.GetPooled(new Event{type=EventType.MouseDown,button=0,mousePosition=p});view.SendEvent(e);}
            void Move(Vector2 p){using var e=PointerMoveEvent.GetPooled(new Event{type=EventType.MouseDrag,button=0,mousePosition=p});view.SendEvent(e);}
            void Up(Vector2 p){using var e=PointerUpEvent.GetPooled(new Event{type=EventType.MouseUp,button=0,mousePosition=p});view.SendEvent(e);}
            Click(root.Q<Button>("addExact"));
            float l=(float)y.Editing.Ship.lengthFoot*.3048f,b=(float)y.Editing.Ship.beamFoot*.3048f;
            var input=NavalCombat.Application.ShipClassPlaceholderRenderAdapter.CreateRenderInput(y.Editing.Ship);
            float h=(float)ShipGraphicLayoutBuilder.Build(input).Freeboard;
            var point=Panel(new Vector3(.3f*b,h,.3f*l));Down(point);Up(point);await Task.Delay(180);
            Check(y.ActiveBattery.mountLocationRecords.Count==2,"Pointer placement creates an exact symmetric pair");
            var mount=y.ActiveBattery.mountLocationRecords[0];var g=y.Editing.Graphic(mount);double startX=g.x;
            var origin=new Vector3((float)g.x*b,(float)g.z,(float)g.y*l);
            var handle=origin+Vector3.right*Mathf.Max(6,l*.09f)*.7f;
            var a=Panel(handle);var c=Panel(handle+Vector3.right*3);Down(a);Move(c);Up(c);await Task.Delay(180);
            Check(Math.Abs(g.x-startX)>.001,"Pointer drag moves the runtime gizmo");
            Check(Math.Abs(y.Editing.Graphic(y.Editing.Partner(mount)).x+g.x)<.00001,"Gizmo movement keeps paired mount mirrored");
            y.EditMount(mount);await Task.Delay(100);
            root.Q<VisualElement>("modalBody").Query<DoubleField>().ToList().First(f=>f.label==ShipyardController.S("Barrels")).value=3;
            Click(Text(root.Q<VisualElement>("modalActions"),ShipyardController.S("Confirm")));await Task.Delay(100);
            Check(y.Editing.Partner(mount).barrels==3,"Mount dialog synchronizes paired barrel count");
            var firstBattery=y.ActiveBattery;preview.StopPlacement();
            var otherBattery=y.Editing.AddBattery();var otherMount=y.Editing.AddMount(otherBattery,MountLocation.After,false);y.Changed();
            preview.TopView();tabs.selectedTabIndex=0;await Task.Delay(180);
            Vector2 MountPoint(MountRecord record)
            {
                var layout=ShipGraphicLayoutBuilder.Build(NavalCombat.Application.ShipClassPlaceholderRenderAdapter.CreateRenderInput(y.Editing.Ship));
                var part=layout.Parts.Single(p=>p.MountRecordId==record.objectId);
                return Panel(new Vector3((float)part.X*b,(float)(part.Z+part.Height/2),(float)part.Y*l));
            }
            void Pick(MountRecord record){var pos=MountPoint(record);Down(pos);Up(pos);}
            Color[] PreviewColors()=>((Mesh)typeof(ShipyardPreview).GetField("mesh",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(preview)).colors;
            bool HasTint()=>PreviewColors().Any(color=>Math.Abs(color.r-.2f)<.001&&Math.Abs(color.g-.95f)<.001&&Math.Abs(color.b-.85f)<.001);
            var beforeSelection=YYZ.XmlUtils.ToXML(y.Editing.Ship);var wasDirty=y.Editing.Dirty;
            var paint=root.Q<DropdownField>("shipPaint");
            int originalPaint=paint.index;
            var colors=PreviewColors();
            bool HasRedBottom(Color[] palette)=>palette.Any(c=>c.r>.3f&&c.g<.06f&&c.b<.05f);
            try
            {
                paint.index=(int)NavalPaintMode.Realistic;await Task.Delay(200);
                var realistic=PreviewColors();
                paint.index=(int)NavalPaintMode.Early;await Task.Delay(200);
                var early=PreviewColors();
                Check(!early.SequenceEqual(realistic)&&HasRedBottom(realistic)&&HasRedBottom(early),"Realistic and Early repaint the preview and retain the red bottom");
                paint.index=(int)NavalPaintMode.Enhanced;await Task.Delay(200);
                var enhanced=PreviewColors();
                Check(NavalPaintPreferences.Mode==NavalPaintMode.Enhanced&&HasRedBottom(enhanced)
                    &&enhanced.SequenceEqual(NavalPaintPreferences.UseEarly(y.Editing.Ship)?early:realistic),"Enhanced displays the selected era in the shipyard");
                var british=new ShipClass{country=CoreUtils.Country.Britain,referenceYear=1898,type=ShipType.Battleship};
                Check(NavalPaintPreferences.UseEarly(british)&&NavalPaintPreferences.UseEarly(british,1902)
                    &&!NavalPaintPreferences.UseEarly(british,1903),"Scenario year takes priority over a ship's design year at the British transition");
                british.referenceYear=1906;
                Check(!NavalPaintPreferences.UseEarly(british)&&NavalPaintPreferences.UseEarly(british,1906,CoreUtils.Country.UnitedStates)
                    &&!NavalPaintPreferences.UseEarly(british,1909,CoreUtils.Country.UnitedStates),"A 1906 British design uses the operating navy's transition year");
                var greek=new ShipClass{country=CoreUtils.Country.Greece,referenceYear=1911,type=ShipType.ArmoredCruiser};
                Check(NavalPaintPreferences.UseEarly(greek,1910)&&!NavalPaintPreferences.UseEarly(greek)
                    &&NavalPaintPreferences.UseEarly(greek,1908,CoreUtils.Country.Turkey)
                    &&!NavalPaintPreferences.UseEarly(greek,1909,CoreUtils.Country.Turkey),
                    "Enhanced switches to Greek grey in 1911 and Ottoman khaki in 1909");
            }
            finally { paint.index=originalPaint; }
            await Task.Delay(200);
            Check(colors.SequenceEqual(PreviewColors())&&y.Editing.Dirty==wasDirty&&YYZ.XmlUtils.ToXML(y.Editing.Ship)==beforeSelection,"Switching paint back restores colours without editing the design");
            Check(!HasTint(),"Unselected mounts retain their normal model colors");
            Pick(mount);await Task.Delay(180);
            Check(y.ActiveBattery==firstBattery&&tabs.activeTab.name=="Battery"&&!y.Modal,"First model click selects the mount's battery and opens its detail page");
            Check(HasTint(),"Selected battery mounts receive a visible model tint");
            Pick(mount);await Task.Delay(80);Check(y.Modal,"Second model click opens the selected mount dialog");Call("Close");
            Pick(otherMount);await Task.Delay(180);
            Check(y.ActiveBattery==otherBattery&&!y.Modal,"Clicking another battery's mount changes selection without opening a dialog");
            var empty=view.LocalToWorld(new Vector2(5,5));Down(empty);Up(empty);
            Check(y.ActiveBattery==otherBattery&&!y.Modal,"Clicking empty preview space preserves the current battery");
            Click(root.Q<Button>("backBattery"));await Task.Delay(180);
            Check(y.ActiveBattery==null&&!HasTint(),"Returning to the battery list clears the model highlight");
            Pick(mount);await Task.Delay(180);
            Check(y.ActiveBattery==firstBattery&&!y.Modal,"A model click also enters battery details from the battery list");
            Check(y.Editing.Dirty==wasDirty&&YYZ.XmlUtils.ToXML(y.Editing.Ship)==beforeSelection,"Model selection never changes ship data or its dirty state");
            tabs.selectedTabIndex=4;await Task.Delay(100);Check(y.MountEditing&&y.ActiveBattery==null,"Torpedo tab edits launcher placement without extra torpedo groups");
            Check(root.Q<Label>("requiredTonnage")==null && root.Q<Label>("tonnageMargin")==null && left.Q<Button>("showWeights")==null,"The preview header has no weight controls");
            var weightTab = tabs.Q<Tab>("Weight");
            tabs.activeTab=weightTab;await Task.Delay(100);
            var load = root.Q<DoubleField>("fuelLoadTons");
            var normal = root.Q<Toggle>("autoFuelLoad");
            var margin = weightTab.Q<Label>("tonnageMargin");
            var total = weightTab.Q<Label>("requiredTonnage");
            Check(tabs.activeTab.name=="Weight" && normal.value && !load.enabledInHierarchy,"Weight page starts at normal load");
            var originalTotal = total.text;
            normal.value=false;
            load.value=y.Editing.Ship.displacementTons;
            Check(margin.ClassListContains("yard-overweight") && originalTotal!=total.text,"Fuel changes the required tonnage and warns on overload");
            normal.value=true;
            Check(!margin.ClassListContains("yard-overweight") && originalTotal==total.text,"Normal load restores the total and clears the warning");
            root.Q<PopupField<DesignMachinery>>("designMachinery").value=DesignMachinery.SteamTurbine;
            Check(originalTotal!=total.text,"Propulsion override updates the weight estimate");
            tabs.activeTab=tabs.Q<Tab>("Remarks");
            const string references="Profile | https://example.org/ship_(1900).jpg";
            const string reconstruction="First fit.\nBridge height estimated.";
            Click(root.Q<Button>("setAppearanceSources"));
            root.Q<TextField>("AppearanceSourcesInput").value=references;
            Click(root.Q<Button>("dialogCancel"));
            Check(string.IsNullOrEmpty(y.Editing.Ship.graphicParameters.source),"Cancel leaves appearance sources unchanged");
            foreach(var (key,value) in new[]{("AppearanceSources",references),("AppearanceNotes",reconstruction)})
            {
                Click(root.Q<Button>("set"+key));
                root.Q<TextField>(key+"Input").value=value;
                Click(root.Q<Button>("dialogConfirm"));
            }
            Check(root.Q<MarkdownRenderer>("AppearanceSourcesValue").Query<Label>().ToList().Any(l=>l.text.Contains("<link=")),"Source URLs render as links");
            tabs.selectedTabIndex=0;Click(root.Q<Button>("saveClass"));await Task.Delay(80);
            Check(!y.Editing.Dirty && y.Catalog.Classes.Count==source.Classes.Count+1,"Save adds a class through the runtime file service");
            var saved=y.Editing.Ship.objectId;var reopened=new ShipClassFile(temp).Classes.Single(s=>s.objectId==saved);
            Check(reopened.authoring.mountPairs.Count==1&&reopened.graphicParameters.mounts.Count==2,"Reopening XML preserves paired exact positions");
            Check(reopened.authoring.machinery==DesignMachinery.SteamTurbine && !reopened.authoring.fuelLoadTons.HasValue,"Reopening XML preserves weight assumptions");
            Check(reopened.graphicParameters.source==references && reopened.graphicParameters.notes==reconstruction,"Reopening XML preserves appearance documentation");
            using(var dossier=NavalCombat.Avalonia.ViewModels.DossierSnapshotFactory.CreateShipClass(reopened))
            {
                var rows=dossier.Tabs.SelectMany(t=>t.Sections).SelectMany(s=>s.Rows).ToArray();
                Check(rows.Any(r=>r.IsMarkdown && r.Summary.Contains("https://example.org/ship_(1900).jpg")) &&
                    rows.Any(r=>r.Summary==reconstruction),"Ship class dossier includes both appearance fields");
            }
            Click(root.Q<Button>("saveAs"));root.Q<VisualElement>("modalBody").Q<TextField>().value="Shipyard copy";Click(Text(root.Q<VisualElement>("modalActions"),ShipyardController.S("SaveAs")));
            Check(y.Editing.Ship.objectId!=saved&&y.Catalog.Classes.Count==source.Classes.Count+2,"Save As creates a separate class");
            Click(root.Q<Button>("openClass"));await Task.Delay(100);root.Q<VisualElement>("modalBody").Q<TextField>().value="Shipyard copy";
            Check(root.Q<VisualElement>("modalBody").Q<ListView>().itemsSource.Count==1,"Class picker filters the catalog");Call("Close");
            Check(y.LastError==null,"No runtime editor errors");
        }
        finally
        {
            typeof(ShipyardController).GetProperty("Catalog").SetValue(y,source);
            NavalText.Instance.SetLanguage(initialCulture);
            y.Editing.Open(source.Classes.First(s=>s.batteryRecords.Any(b=>b.shellSizeInch>=12)));
            root.Q<TabView>("parameterTabs").selectedTabIndex=0;Call("Close");Call("Build");
            File.Delete(temp);if(File.Exists(temp+".bak"))File.Delete(temp+".bak");
        }
        var report="PASS\n"+string.Join("\n",results);Directory.CreateDirectory(".artifacts");File.WriteAllText(".artifacts/shipyard-validation.txt",report);return report;
    }
}
}
