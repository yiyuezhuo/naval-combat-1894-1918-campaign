using System.Reflection;
using NavalCombat.Application.Editing;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class ShipyardController
{
    public sealed class ValueRow { public double value; }
    static (string,string)[] Fields<T>()=>typeof(T).GetFields(BindingFlags.Public|BindingFlags.Instance).Select(f=>(f.Name,FieldLabel(f.Name))).ToArray();
    static List<(string Name,Color Color,List<Vector2> Points)> Lines(string name,IEnumerable<Vector2> points)=>new(){(name,new Color(.25f,.85f,.8f),points.ToList())};
    static List<(string Name,Color Color,List<Vector2> Points)> PenetrationLines(List<PenetrationTableRecord> rows)=>new()
    {
        (S("VerticalArmor"),new Color(.25f,.85f,.8f),rows.Select(r=>new Vector2((float)r.distanceYards,(float)r.verticalPenetrationInchs)).ToList()),
        (S("HorizontalArmor"),new Color(1,.7f,.3f),rows.Select(r=>new Vector2((float)r.distanceYards,(float)r.horizontalPenetrationInchs)).ToList())
    };
    void ScalarCurve(VisualElement p,string title,string key,Func<List<double>> get,Action<List<double>> set)=>Curve(p,title,key,()=>get().Select(x=>new ValueRow{value=x}).ToList(),rows=>set(rows.Select(r=>r.value).ToList()),new[]{("value",S("RemainingSpeed"))},rows=>Lines(S("SpeedAxis"),rows.Select((r,i)=>new Vector2(i,(float)r.value))),true);
    void ScalarTable(VisualElement p,string title,Func<List<double>> get,Action<List<double>> set,bool integers=false)=>TableButton(p,title,null,()=>get().Select(x=>new ValueRow{value=x}).ToList(),r=>set(r.Select(x=>integers?Math.Round(x.value):x.value).ToList()),new[]{("value",S("LevelCount"))});
    void Curve<T>(VisualElement p,string title,string key,Func<List<T>> get,Action<List<T>> set,(string,string)[] columns,Func<List<T>,List<(string Name,Color Color,List<Vector2> Points)>> lines,bool steps=false)where T:new()
    {
        Section(p,title);var row=Row(p);Button(row,S("OpenChart"),()=>EditTable(title,key,get,set,columns,lines,steps),"editChart:"+key,true);if(key!=null)Auto(row,key);
        var chart=new ShipyardChart{name=key,Series=()=>lines(get()),Steps=steps};p.Add(chart);chart.RegisterCallback<ClickEvent>(_=>EditTable(title,key,get,set,columns,lines,steps));refresh.Add(chart.Refresh);
    }
    void TableButton<T>(VisualElement p,string title,string key,Func<List<T>> get,Action<List<T>> set,(string,string)[] columns)where T:new()
    {var row=Row(p);Button(row,title+"…",()=>EditTable(title,key,get,set,columns),browse:true);if(key!=null)Auto(row,key);}
    void EditTable<T>(string title,string key,Func<List<T>> get,Action<List<T>> set,(string,string)[] columns,Func<List<T>,List<(string Name,Color Color,List<Vector2> Points)>> lines=null,bool steps=false)where T:new()
    {
        var rows=ShipClassEditing.Copy(get());var body=Dialog(title);bool editable=key==null||!Editing.Automatic(key);
        var custom=new Toggle(S("Custom")){value=editable};if(key!=null&&!Inspecting)body.Add(custom);
        var split=Row(body);ShipyardChart chart=null;
        if(lines!=null){chart=new ShipyardChart{Series=()=>lines(rows),Steps=steps};chart.AddToClassList("yard-chart-large");split.Add(chart);}
        var table=new ScrollView(ScrollViewMode.VerticalAndHorizontal);table.AddToClassList("yard-table");split.Add(table);
        void Draw(){table.Clear();TableRows(table,rows,columns,()=>{Draw();chart?.Refresh();},()=>chart?.Refresh());table.SetEnabled(Inspecting||editable);}
        custom.RegisterValueChangedCallback(e=>{editable=e.newValue;table.SetEnabled(Inspecting||editable);});Draw();
        ActionButton(S("Confirm"),()=>
        {
            ValidateTable(rows,columns);
            if(editable){set(rows);if(key!=null)Editing.SetAutomatic(key,false);}
            else if(key!=null)Editing.SetAutomatic(key,true);
            Close();Changed();
        });ActionButton(S("Cancel"),Close);
    }
    void TableRows<T>(VisualElement table,List<T> rows,(string,string)[] columns,Action rebuild,Action edited)where T:new()
    {
        var head=new VisualElement();head.AddToClassList("yard-table-row");table.Add(head);
        var indexHeader=new Label("#");indexHeader.AddToClassList("yard-index");head.Add(indexHeader);
        foreach(var column in columns){var label=new Label(column.Item2);label.AddToClassList("yard-cell");head.Add(label);}
        foreach(var record in rows.ToArray())
        {
            var row=new VisualElement();row.AddToClassList("yard-table-row");table.Add(row);
            var index=new Label(rows.IndexOf(record).ToString());index.AddToClassList("yard-index");row.Add(index);
            foreach(var column in columns)
            {
                var field=typeof(T).GetField(column.Item1);var input=ObjectField(row,"",record,field,edited);input.AddToClassList("yard-cell");
            }
            Button(row,"×",()=>{rows.Remove(record);rebuild();});
        }
        Button(table,S("AddRow"),()=>{rows.Add(new T());rebuild();});
    }
    VisualElement ObjectField(VisualElement parent,string label,object record,FieldInfo field,Action edited)
    {
        VisualElement input;
        if(field.FieldType.IsEnum)
        {
            var f=new PopupField<Enum>(label,Enum.GetValues(field.FieldType).Cast<Enum>().ToList(),(Enum)field.GetValue(record),EnumLabel,EnumLabel);f.RegisterValueChangedCallback(e=>{field.SetValue(record,e.newValue);edited?.Invoke();});input=f;
        }
        else if(field.FieldType==typeof(bool))
        {var f=new Toggle(label){value=(bool)field.GetValue(record)};f.RegisterValueChangedCallback(e=>{field.SetValue(record,e.newValue);edited?.Invoke();});input=f;}
        else if(field.FieldType==typeof(string))
        {var f=new TextField(label){value=(string)field.GetValue(record)??"",isDelayed=true};f.RegisterValueChangedCallback(e=>{field.SetValue(record,e.newValue);edited?.Invoke();});input=f;}
        else
        {
            var f=new DoubleField(label){value=Convert.ToDouble(field.GetValue(record)),isDelayed=true};
            f.RegisterValueChangedCallback(e=>{if(!double.IsFinite(e.newValue)){f.SetValueWithoutNotify(Convert.ToDouble(field.GetValue(record)));return;}field.SetValue(record,field.FieldType==typeof(int)?(object)(int)Math.Round(e.newValue):e.newValue);edited?.Invoke();});input=f;
        }
        input.AddToClassList("yard-field");if(Inspecting)input.SetEnabled(false);parent.Add(input);return input;
    }
    static void ValidateTable<T>(List<T> rows,(string,string)[] columns)
    {
        if(rows.Count==0)throw new ArgumentException(S("TableRequired"));
        foreach(var r in rows)foreach(var column in columns)
        {
            var value=typeof(T).GetField(column.Item1).GetValue(r);
            if(value is double d && (!double.IsFinite(d)||d<0))throw new ArgumentException(S("ColumnNonnegative",column.Item2));
        }
        var key=columns[0].Item1;
        if(key is "distanceYards" or "thresholdSpeedKnots" or "speedThresholdKnot" or "rangeYards")
        {
            var field=typeof(T).GetField(key);var values=rows.Select(r=>Convert.ToDouble(field.GetValue(r))).ToArray();
            if(values.Distinct().Count()!=values.Length || values.Zip(values.Skip(1),(a,b)=>a<b).Any(v=>!v))throw new ArgumentException(S("IncreasingThresholds"));
        }
    }
    sealed class ArcRow
    {
        public double startDeg, CoverageDeg;
        public bool isCrossDeckFire;
        public MountArcRecord Sector() => new() { startDeg = startDeg, CoverageDeg = CoverageDeg, isCrossDeckFire = isCrossDeckFire };
    }

    void MountSectors(VisualElement parent, MountRecord edit)
    {
        var status = new Label();
        var table = new VisualElement();
        void Status() => status.text = S(edit.EffectiveArcs.Count == 0 ? "ArcRequired" :
            edit.arcOverride == null ? "ArcsAutomatic" : "ArcsCustom");

        void Display()
        {
            table.Clear();
            Status();
            var rows = edit.EffectiveArcs.Select(a => new ArcRow {
                startDeg = a.startDeg, CoverageDeg = a.CoverageDeg, isCrossDeckFire = a.isCrossDeckFire
            }).ToList();
            void Commit()
            {
                edit.arcOverride = rows.Select(row => row.Sector()).ToArray();
                Status();
            }
            TableRows(table, rows, new[] { ("startDeg", S("ArcStart")), ("CoverageDeg", S("ArcCoverage")),
                ("isCrossDeckFire", S("CrossDeck")) }, () => { Commit(); Display(); }, Commit);
        }

        void Choices<T>(T current, Action<T> set) where T : struct, Enum
        {
            var values = Enum.GetValues(typeof(T)).Cast<T>().ToList();
            var choices = new RadioButtonGroup(S("Mounting"), values.Select(v => EnumLabel(v)).ToList())
                { value = values.IndexOf(current) };
            choices.SetEnabled(!Inspecting);
            choices.RegisterValueChangedCallback(e =>
            {
                if (e.newValue < 0 || e.newValue >= values.Count) return;
                set(values[e.newValue]);
                Display();
            });
            parent.Add(choices);
        }
        if (edit is GunMountRecord gun) Choices(gun.gunMounting, v => gun.gunMounting = v);
        if (edit is TorpedoMountRecord tube) Choices(tube.torpedoMounting, v => tube.torpedoMounting = v);
        parent.Add(status);
        parent.Add(table);
        Button(parent, S("ResetArcs"), () => { edit.arcOverride = null; Display(); });
        Display();
    }

    public void EditMount(MountRecord mount)
    {
        if(!MountEditing||!ActiveMount(mount))return;
        var staging=new ShipClassEditing();staging.Open(Ship);
        var edit=staging.Mounts.First(m=>m.objectId==mount.objectId);
        var body=Dialog(S("MountTitle",mount.mountLocationAcronym));var scroll=new ScrollView();scroll.AddToClassList("yard-table");body.Add(scroll);
        var pair=Editing.Partner(mount);scroll.Add(new Label(pair==null?S("Unpaired"):S("Paired",pair.mountLocationAcronym)));
        ObjectField(scroll,S("Barrels"),edit,typeof(MountRecord).GetField("barrels"),null);
        MountSectors(scroll, edit);
        ShipGraphicMountOverride graphics=null;bool customAppearance=false;
        if(edit is TorpedoMountRecord torp)
        {
            ObjectField(scroll,S("ReloadLimit"),torp,typeof(TorpedoMountRecord).GetField("reloadLimit"),null);
            var fold=new Foldout{text=S("TorpedoAppearance"),value=false};scroll.Add(fold);
            foreach(var f in typeof(TorpedoGraphicParameters).GetFields().Where(f=>f.Name is not ("x" or "y" or "z" or "customPosition")))ObjectField(fold,GraphicLabel(f.Name),torp.torpedoGraphic,f,null);
        }
        else
        {
            customAppearance=staging.Graphic(edit)!=null;graphics=staging.Graphic(edit,true);
            var current=(GunMountRecord)edit;
            var siblings=staging.Battery(edit).mountLocationRecords;
            bool CanLink(GunMountRecord lower)
            {
                if(lower==current||lower.mountLocation!=current.mountLocation)return false;
                var seen=new HashSet<GunMountRecord>{current};
                for(var at=lower;at!=null;at=siblings.FirstOrDefault(m=>m.objectId==at.superfiresOverMountId))
                    if(!seen.Add(at))return false;
                return true;
            }
            var candidates=siblings.Where(CanLink).ToList();
            if(candidates.Count>0 || !string.IsNullOrEmpty(current.superfiresOverMountId))
            {
                var labels=new List<string>{S("NoLowerMount")};
                labels.AddRange(candidates.Select(m=>$"{m.mountLocationAcronym} #{siblings.IndexOf(m)+1}"));
                var link=new RadioButtonGroup(S("AboveMount"),labels) {
                    value=candidates.FindIndex(m=>m.objectId==current.superfiresOverMountId)+1
                };
                scroll.Add(link);link.SetEnabled(!Inspecting);
                link.RegisterValueChangedCallback(e=>current.superfiresOverMountId=e.newValue<=0?null:candidates[e.newValue-1].objectId);
            }
            var autoZ=new Toggle(S("AutoHeight")){value=graphics.AutomaticHeight};
            var zField=new DoubleField(S("Structure.Z")){value=graphics.z,isDelayed=true};
            scroll.Add(autoZ);scroll.Add(zField);
            autoZ.SetEnabled(!Inspecting);zField.SetEnabled(!Inspecting&&!autoZ.value);
            void UpdateZ()
            {
                if(graphics.AutomaticHeight)
                    zField.SetValueWithoutNotify(staging.StructureLayout().Parts.First(p=>p.MountRecordId==edit.objectId).Z);
            }
            UpdateZ();
            scroll.RegisterCallback<ChangeEvent<int>>(_=>UpdateZ());
            autoZ.RegisterValueChangedCallback(e=>{
                UpdateZ();
                graphics.z=zField.value;
                graphics.heightMode=e.newValue?GunHeightMode.Automatic:GunHeightMode.Manual;
                UpdateZ();zField.SetEnabled(!e.newValue);
            });
            zField.RegisterValueChangedCallback(e=>{if(double.IsFinite(e.newValue))graphics.z=e.newValue;});
            var toggle=new Toggle(S("CustomAppearance")){value=customAppearance};scroll.Add(toggle);if(Inspecting)toggle.SetEnabled(false);
            var fold=new Foldout{text=S("GunAppearance"),value=false};scroll.Add(fold);fold.SetEnabled(customAppearance);
            toggle.RegisterValueChangedCallback(e=>{customAppearance=e.newValue;fold.SetEnabled(customAppearance);});
            foreach(var f in typeof(ShipGraphicMountOverride).GetFields().Where(f=>f.Name is not ("batteryId" or "mountRecordId" or "automaticPosition" or "heightMode" or "x" or "y" or "z")))ObjectField(fold,GraphicLabel(f.Name),graphics,f,null);
        }
        void Apply()
        {
            if(edit.barrels<1 || edit.EffectiveArcs.Count==0 || edit.EffectiveArcs.Any(a=>!double.IsFinite(a.startDeg)||!double.IsFinite(a.CoverageDeg)||a.CoverageDeg<=0||a.CoverageDeg>360))throw new ArgumentException(S("MountValidation"));
            mount.barrels=edit.barrels;mount.arcOverride=edit.arcOverride;
            if(mount is GunMountRecord g && edit is GunMountRecord eg){g.gunMounting=eg.gunMounting;g.superfiresOverMountId=eg.superfiresOverMountId;}
            if(mount is TorpedoMountRecord t && edit is TorpedoMountRecord et){t.torpedoMounting=et.torpedoMounting;t.reloadLimit=et.reloadLimit;t.torpedoGraphic=et.torpedoGraphic;}
            else if(graphics!=null)
            {
                var old=Editing.Graphic(mount);if(old!=null)Ship.graphicParameters.mounts.Remove(old);
                if(customAppearance || !graphics.automaticPosition || !graphics.AutomaticHeight){Ship.graphicParameters??=Ship.AutomaticHull();Ship.graphicParameters.mounts.Add(graphics);}
            }
            Editing.SyncPair(mount);Changed();
        }
        ActionButton(S("Confirm"),()=>{Apply();Close();Build();});
        ActionButton(S("MoveMount"),()=>{Apply();Close();preview.MoveMount(mount);});
        ActionButton(S("AutoLayout"),()=>
        {
            if(graphics!=null){graphics.automaticPosition=true;graphics.heightMode=GunHeightMode.Automatic;}
            if(edit is TorpedoMountRecord t)t.torpedoGraphic.customPosition=false;
            Apply();Close();Build();
        });
        ActionButton(pair==null?S("Delete"):S("DeletePair"),()=>{Close();Editing.DeleteMount(mount,true);Build();});ActionButton(S("Cancel"),Close);
    }
    void Ballistics(BatteryRecord b)
    {
        var metadata=ShipClassEditing.Copy(b.metaInfoMcCoyOkun ?? new BatteryRecordMetaInfoMcCoyOkun {ballisticSample=BallisticSampleCatalog.All().First()});
        metadata.ballisticSample??=BallisticSampleCatalog.All().First();
        var sample=metadata.ballisticSample;sample.ProjectileDiameter=b.shellSizeInch;sample.ProjectileWeight=b.shellWeightPounds;sample.MaxRange=b.rangeYards;
        var body=Dialog(S("BallisticsTitle"));var scroll=new ScrollView();scroll.AddToClassList("yard-table");body.Add(scroll);
        BatteryCalculation result=null;
        foreach(var f in typeof(BallisticSample).GetFields().Where(f=>f.Name!="Id"))ObjectField(scroll,GraphicLabel(f.Name),sample,f,()=>result=null);
        ObjectField(scroll,S("FireDelay"),metadata,typeof(BatteryRecordMetaInfoMcCoyOkun).GetField("fallToNextFireSeconds"),()=>result=null);
        if(Inspecting)return;
        var status=new Label(S("BallisticsHint"));body.Add(status);
        var model=new PopupField<PenetrationModel>(S("ArmorModel"),Enum.GetValues(typeof(PenetrationModel)).Cast<PenetrationModel>().ToList(),PenetrationModel.Mixed,v=>EnumLabel(v),v=>EnumLabel(v));body.Add(model);
        model.RegisterValueChangedCallback(_=>result=null);var cancellation=new CancellationTokenSource();
        var calculate=Button(Q<VisualElement>("modalActions"),S("Calculate"),()=>{});
        calculate.clicked+=async ()=>
        {
            calculate.SetEnabled(false);scroll.SetEnabled(false);model.SetEnabled(false);result=null;status.text=S("Calculating");
            try
            {
                var copy=ShipClassEditing.Copy(b);var input=sample.Clone();var delay=metadata.fallToNextFireSeconds;var selected=(PenetrationModel)model.value;
                result=await Task.Run(()=>BatteryPenetration.Calculate(copy,input,delay,selected,true,cancellation.Token));
                if(!cancellation.IsCancellationRequested)status.text=S("Calculated",result.Records.Count,string.Join(" · ",result.Warnings.Take(3)));
            }
            catch(OperationCanceledException){}catch(Exception e){status.text=e.Message;}
            finally{calculate.SetEnabled(true);scroll.SetEnabled(true);model.SetEnabled(true);}
        };
        ActionButton(S("ApplyResult"),()=>{if(result==null)throw new ArgumentException(S("CalculateFirst"));Editing.ApplyBallistics(b,result);Close();Changed();Build();});
        ActionButton(S("Cancel"),()=>{cancellation.Cancel();Close();});
    }
    static string GraphicLabel(string field)=>field switch
    {
        "width"=>S("Field.width"), "length"=>S("Field.length"), "height"=>S("Field.height"), "barbetteDiameter"=>S("Field.barbetteDiameter"),
        "barrelLength"=>S("Field.barrelLength"),"exposedBarrelLength"=>S("Field.exposedBarrelLength"),"restAngle"=>S("Field.restAngle"),
        "appearance"=>S("Field.appearance"),"housingShape"=>S("Field.housingShape"),"fixedHousing"=>S("Field.fixedHousing"), "installation"=>S("Field.installation"),
        "tubeLength"=>S("Field.tubeLength"),"tubeDiameter"=>S("Field.tubeDiameter"),"tubeSpacing"=>S("Field.tubeSpacing"),"tubeAxisHeight"=>S("Field.tubeAxisHeight"),
        "tubePivot"=>S("Field.tubePivot"),"tubeSplay"=>S("Field.tubeSplay"),"stowedAngle"=>S("Field.stowedAngle"),
        "ProjectileDiameter"=>S("Field.ProjectileDiameter"),"ProjectileWeight"=>S("Field.ProjectileWeight"),"ProjectileBodyWeight"=>S("Field.ProjectileBodyWeight"),
        "WindscreenWeight"=>S("Field.WindscreenWeight"),"MuzzleVelocity"=>S("Field.MuzzleVelocity"),"MaxRange"=>S("MaximumRange"),_=>FieldLabel(field)
    };
}
}
