using NavalCombatCore;
using Vector2 = UnityEngine.Vector2;
using Color = UnityEngine.Color;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class ShipyardController
{
    string structureId;
    public bool StructureSnap {get;private set;}=true;
    public string ActiveStructureId=>page=="Appearance"?structureId:null;
    public ShipGraphicStructure ActiveStructure=>ActiveStructureId==null?null:Editing.Structure(ActiveStructureId);
    public bool HighlightStructure(string id)=>!string.IsNullOrEmpty(id)&&(id==ActiveStructureId||id==ActiveStructure?.mirrorId);
    static string StructureKind(ShipGraphicPartKind kind)=>S("Structure.Kind."+kind);
    string StructureName(ShipGraphicPart p)
    {
        var s=Editing.Structure(p.StructureId);
        return s?.name!=null&&new[]{s.name.english,s.name.japanese,s.name.chineseSimplified,s.name.chineseTraditional}.Any(v=>!string.IsNullOrWhiteSpace(v))?DisplayName(s.name)
            :S("Structure.DefaultName",StructureKind(p.Kind),Editing.StructureLayout().Parts.Where(v=>v.Kind==p.Kind).ToList().FindIndex(v=>v.StructureId==p.StructureId)+1);
    }
    public void ActivateStructure(string id)
    {
        if(Modal||Editing.StructurePart(id)==null)return;
        preview.StopPlacement();
        var tabs=Q<TabView>("parameterTabs");tabs.selectedTabIndex=tabs.Query<Tab>().ToList().FindIndex(t=>t.name=="Appearance");
        page="Appearance";battery=null;rapid=null;torpedo=false;structureId=id;Build();
    }
    void CustomizeAppearance()
    {
        var parts=Editing.StructureLayout().Parts.Where(p=>ShipGraphicLayoutBuilder.IsStructure(p.Kind)).ToList();
        int selected=parts.FindIndex(p=>p.StructureId==structureId);
        Editing.CustomizeStructures();
        structureId=selected>=0?Ship.graphicParameters.structures[selected].objectId:null;Build();
    }
    void OutlineEditor(VisualElement parent, ShipGraphicStructure s)
    {
        var row=Row(parent);
        void Preset(OutlineStation[] value){s.halfOutline=value;Changed();Build();}
        Button(row,S("Outline.Box"),()=>Preset(new OutlineStation[]{new(.5,-.5),new(.5,.5)}));
        Button(row,S("Outline.Bevel"),()=>Preset(new OutlineStation[]{new(.28,-.5),new(.5,-.32),new(.5,.32),new(.28,.5)}));
        if(s.halfOutline==null)return;
        Button(row,S("Outline.Reset"),()=>Preset(null));
        if(!ShipGraphicPart.ValidOutline(s.halfOutline))return;
        var pad=new VisualElement{name="outlinePlan"};
        pad.style.height=155;pad.style.flexShrink=0;pad.style.backgroundColor=new Color(.10f,.15f,.18f);
        parent.Add(pad);
        var hint=new Label(S("Outline.Hint"));hint.style.whiteSpace=WhiteSpace.Normal;parent.Add(hint);
        var windows=new Toggle(S("Outline.Windows")){value=s.windowBand};
        var rail=new Toggle(S("Outline.Rail")){value=s.roofRail};
        parent.Add(windows);parent.Add(rail);
        windows.SetEnabled(!Inspecting);rail.SetEnabled(!Inspecting);
        windows.RegisterValueChangedCallback(e=>{s.windowBand=e.newValue;Changed();});
        var screen=new Toggle(S("Outline.Screen")){value=s.screenedRail};
        var glass=new Toggle(S("Outline.Windscreen")){name="forwardWindscreen",value=s.forwardWindscreen,tooltip=S("Outline.WindscreenHint")};
        parent.Add(screen);parent.Add(glass);
        void UpdateRailOptions()
        {
            screen.SetEnabled(!Inspecting && s.roofRail);
            glass.SetEnabled(!Inspecting && s.roofRail);
        }
        UpdateRailOptions();
        rail.RegisterValueChangedCallback(e=>{s.roofRail=e.newValue;UpdateRailOptions();Changed();});
        screen.RegisterValueChangedCallback(e=>{s.screenedRail=e.newValue;Changed();});
        glass.RegisterValueChangedCallback(e=>{s.forwardWindscreen=e.newValue;Changed();});
        // Station space: bow to the right. Show both sides and edit either.
        Vector2 Size()=>new(Math.Max(1,pad.contentRect.width-24),pad.contentRect.height-24);
        Vector2 Point(OutlineStation a,int side)=>new(12+Size().x*(float)(a.y+.5),12+Size().y*(float)(.5+side*a.x));
        int selected=-1,dragging=-1;
        var selectEdge=new Toggle(S("Outline.SelectEdge")){name="selectOutlineEdge",tooltip=S("Outline.EdgeHint")};
        var follow=new Toggle(S("Outline.FollowHull")){name="followHull"};
        var inset=new DoubleField(S("Outline.Inset")){name="edgeInset",isDelayed=true,tooltip=S("Outline.InsetHint")};
        var wall=new DoubleField(S("Outline.Bulwark")){name="bulwarkHeight",isDelayed=true,tooltip=S("Outline.BulwarkHint")};
        var projection=new DoubleField(S("Outline.Sponson")){name="sponsonProjection",isDelayed=true};
        var warning=new Label(S("Outline.InvalidBinding"));
        warning.style.whiteSpace=WhiteSpace.Normal;
        var options=new VisualElement();
        parent.Insert(parent.IndexOf(hint)+1,options);
        if(!Inspecting){options.Add(selectEdge);options.Add(follow);options.Add(inset);options.Add(wall);options.Add(projection);}
        options.Add(warning);

        OutlineStation[] drawn=null;
        int[] indices=null;
        double widthRatio=1;
        int Index(int i)=>indices==null?i:indices[i];
        bool BoundPoint(int i)=>s.halfOutline[i].followHull || i>0&&s.halfOutline[i-1].followHull;
        void UpdateOutline()
        {
            if(s.halfOutline==null)return;
            var part=Editing.StructurePart(s.objectId);
            indices=part?.OutlineControlIndices;
            drawn=indices==null?s.halfOutline:part.HalfOutline;
            widthRatio=indices==null?1:part.Width/s.width;
            bool centered=part!=null && Math.Abs(part.X)<=1e-7;
            bool active=selected>=0 && selected+1<s.halfOutline.Length;
            var a=active?s.halfOutline[selected]:default;
            follow.style.display=active?DisplayStyle.Flex:DisplayStyle.None;
            follow.SetValueWithoutNotify(a.followHull);
            follow.SetEnabled(!Inspecting && active && (a.followHull || centered && a.y<s.halfOutline[selected+1].y));
            inset.style.display=a.followHull?DisplayStyle.Flex:DisplayStyle.None;
            inset.SetValueWithoutNotify(a.insetMeters);
            wall.style.display=a.followHull?DisplayStyle.Flex:DisplayStyle.None;
            wall.SetValueWithoutNotify(a.bulwarkHeight);
            projection.style.display=wall.style.display;
            projection.SetValueWithoutNotify(a.sponsonProjection);
            warning.style.display=indices==null && s.halfOutline.Any(v=>v.followHull)?DisplayStyle.Flex:DisplayStyle.None;
            hint.text=selectEdge.value?S("Outline.EdgeHint"):S("Outline.Hint");
            pad.MarkDirtyRepaint();
        }
        refresh.Add(UpdateOutline);
        UpdateOutline();
        pad.generateVisualContent+=ctx=>{
            var painter=ctx.painter2D;
            painter.lineWidth=2;painter.strokeColor=Color.white;painter.fillColor=new Color(.29f,.48f,.57f);
            painter.BeginPath();painter.MoveTo(Point(drawn[0],1));
            foreach(var v in drawn.Skip(1))painter.LineTo(Point(v,1));
            foreach(var v in drawn.Reverse())painter.LineTo(Point(v,-1));
            painter.ClosePath();painter.Fill();painter.Stroke();
            for(int i=0;i<s.halfOutline.Length-1;i++)
            {
                if(i!=selected && !s.halfOutline[i].followHull)continue;
                painter.strokeColor=i==selected?Color.yellow:indices==null?Color.red:Color.cyan;
                painter.lineWidth=3;
                foreach(int side in new[]{1,-1})
                {
                    painter.BeginPath();painter.MoveTo(Point(drawn[Index(i)],side));
                    for(int j=Index(i)+1;j<=Index(i+1);j++)painter.LineTo(Point(drawn[j],side));
                    painter.Stroke();
                }
            }
            painter.fillColor=new Color(1,.76f,.29f);
            for(int i=0;i<s.halfOutline.Length;i++)foreach(int side in new[]{1,-1})
            {
                painter.BeginPath();painter.Arc(Point(drawn[Index(i)],side),4,0,360);painter.Fill();
            }
        };
        if(Inspecting)return;
        selectEdge.RegisterValueChangedCallback(_=>{selected=-1;UpdateOutline();});
        void SetInset(double metres)
        {
            // Neighbouring bound segments share a handle, hence a common offset.
            var p=s.halfOutline;
            int first=selected;
            while(first>0 && p[first-1].followHull)first--;
            for(int i=first;i<p.Length-1&&p[i].followHull;i++)p[i].insetMeters=metres;
        }
        follow.RegisterValueChangedCallback(e=>{
            if(selected<0)return;
            var p=s.halfOutline;
            p[selected].followHull=e.newValue;
            if(e.newValue)SetInset(selected>0 && p[selected-1].followHull?p[selected-1].insetMeters:
                p[selected+1].followHull?p[selected+1].insetMeters:0);
            else {p[selected].insetMeters=0;p[selected].bulwarkHeight=0;p[selected].sponsonProjection=0;}
            Changed();
        });
        inset.RegisterValueChangedCallback(e=>{
            if(selected<0||!s.halfOutline[selected].followHull)return;
            if(!double.IsFinite(e.newValue)||e.newValue<0){UpdateOutline();return;}
            SetInset(e.newValue);Changed();
        });
        projection.RegisterValueChangedCallback(e=>{
            if(selected<0||!s.halfOutline[selected].followHull)return;
            if(!double.IsFinite(e.newValue)||e.newValue<0){UpdateOutline();return;}
            s.halfOutline[selected].sponsonProjection=e.newValue;Changed();
        });
        wall.RegisterValueChangedCallback(e=>{
            if(selected<0||!s.halfOutline[selected].followHull)return;
            if(!double.IsFinite(e.newValue)||e.newValue<0||e.newValue>10){UpdateOutline();return;}
            s.halfOutline[selected].bulwarkHeight=e.newValue;Changed();
        });
        bool Commit(List<OutlineStation> points)
        {
            var path=points.ToArray();
            if(!ShipGraphicPart.ValidOutline(path))return false;
            selected=-1;s.halfOutline=path;Changed();return true;
        }
        pad.RegisterCallback<PointerDownEvent>(e=>{
            if(e.button>1)return;
            var points=s.halfOutline.ToList();
            Vector2 pos=e.localPosition;
            int side=pos.y>=pad.contentRect.height/2?1:-1;
            Vector2 Handle(int i)=>Point(drawn[Index(i)],side);
            int nearest=Enumerable.Range(0,points.Count).OrderBy(i=>Vector2.Distance(Handle(i),pos)).First();
            if(!selectEdge.value && Vector2.Distance(Handle(nearest),pos)<8)
            {
                if(e.button==1)
                {
                    if(nearest>0 && nearest<points.Count-1 && !BoundPoint(nearest)){points.RemoveAt(nearest);Commit(points);}
                    e.StopPropagation();return;
                }
                dragging=nearest;
            }
            else if(e.button==0)
            {
                int hit=-1;float best=8,where=0;
                for(int i=0;i<points.Count-1;i++)
                for(int j=Index(i);j<Index(i+1);j++)
                {
                    var u=Point(drawn[j],side);var d=Point(drawn[j+1],side)-u;
                    if(d.sqrMagnitude==0)continue;
                    float t=Math.Clamp(Vector2.Dot(pos-u,d)/d.sqrMagnitude,0,1);
                    float distance=Vector2.Distance(pos,u+d*t);
                    if(distance<best){best=distance;hit=i;where=t;}
                }
                if(hit<0)return;
                if(selectEdge.value || points[hit].followHull)
                {
                    selected=hit;UpdateOutline();e.StopPropagation();return;
                }
                if(where<=0||where>=1)return;
                var a=drawn[Index(hit)];var b=drawn[Index(hit+1)];
                points.Insert(hit+1,new(Math.Min(.5,(a.x+(b.x-a.x)*where)*widthRatio),a.y+(b.y-a.y)*where));
                if(Commit(points))dragging=hit+1;
            }
            if(dragging>=0){pad.CapturePointer(e.pointerId);e.StopPropagation();}
        });
        pad.RegisterCallback<PointerMoveEvent>(e=>{
            if(dragging<0||!pad.HasPointerCapture(e.pointerId))return;
            var points=s.halfOutline.ToList();
            var pos=e.localPosition;
            var v=points[dragging];
            if(!BoundPoint(dragging))v.x=Math.Clamp(Math.Abs((pos.y-12)/Size().y-.5)*widthRatio,0,.5);
            if(dragging>0&&dragging<points.Count-1)
                v.y=Math.Clamp((pos.x-12)/Size().x-.5,points[dragging-1].y,points[dragging+1].y);
            points[dragging]=v;Commit(points);
            e.StopPropagation();
        });
        pad.RegisterCallback<PointerUpEvent>(e=>pad.ReleasePointer(e.pointerId));
        pad.RegisterCallback<PointerCaptureOutEvent>(_=>dragging=-1);
    }

    void ObserverEditor(VisualElement parent)
    {
        var g=Ship.graphicParameters;
        var manual=new Toggle(S("Outline.Observer")){name="customObserver",value=g.customObserver};
        parent.Add(manual);
        manual.RegisterValueChangedCallback(e=>{
            if(e.newValue)
            {
                var observer=Editing.StructureLayout().Observer;
                g.observerX=observer.X/(Ship.beamFoot*.3048);
                g.observerY=observer.Y/(Ship.lengthFoot*.3048);
                g.observerZ=observer.Z;
            }
            g.customObserver=e.newValue;Changed();Build();
        });
        if(!g.customObserver)return;
        Number(parent,S("Structure.X"),()=>g.observerX*100,v=>g.observerX=v/100,signed:true,id:"observerX");
        Number(parent,S("Structure.Y"),()=>g.observerY*100,v=>g.observerY=v/100,signed:true,id:"observerY");
        Number(parent,S("Structure.Z"),()=>g.observerZ,v=>g.observerZ=v,id:"observerZ");
    }

    public bool HideFittings {get;private set;}
    ShipDeckFitting activeFitting;

    void FittingEditor(VisualElement p,ShipGraphicStructure s)
    {
        var items=s.fittings??Array.Empty<ShipDeckFitting>();
        var selected=items.FirstOrDefault(f=>ReferenceEquals(f,activeFitting));
        var group=new Foldout {name="fittings", text=S("Fitting.Title")+" ("+items.Length+")",value=selected!=null};
        p.Add(group);
        void Add(ShipDeckFitting[] additions)
        {
            if(additions.Length==0){Hint(S("Fitting.NoRoom"));return;}
            s.fittings=items.Concat(additions).ToArray();
            activeFitting=additions[0];Changed();Build();
        }
        for(int i=0;i<items.Length;i++)
        {
            var item=items[i];
            Button(group,(ReferenceEquals(item,selected)?"▶ ":"")+(i+1)+" · "+S("Fitting."+item.kind),
                ()=>{activeFitting=item;Build();},"fitting"+i,browse:true);
        }
        if(selected!=null)
        {
            if(selected.IsRowboat)
            {
                var cover=new Toggle(S("Fitting.Canvas")){name="fittingCanvas",value=selected.kind==ShipFittingKind.CoveredBoat};
                group.Add(cover);
                if(!Inspecting)cover.RegisterValueChangedCallback(e=>{
                    selected.kind=e.newValue?ShipFittingKind.CoveredBoat:ShipFittingKind.OpenBoat;
                    Changed();Build();
                });
            }
            Number(group,S("Fitting.X"),()=>selected.x,v=>selected.x=v,signed:true,id:"fittingX");
            Number(group,S("Fitting.Y"),()=>selected.y,v=>selected.y=v,signed:true,id:"fittingY");
            Number(group,S("Fitting.Z"),()=>selected.z,v=>selected.z=v,signed:true,id:"fittingZ");
            Number(group,S("Fitting.Heading"),()=>selected.heading,v=>selected.heading=v%360,signed:true,id:"fittingHeading");
            Number(group,S("Structure.Width"),()=>selected.width,v=>selected.width=Math.Max(.01,v),id:"fittingWidth");
            Number(group,S((selected.kind is ShipFittingKind.Derrick or ShipFittingKind.Strut)?"Fitting.Reach":"Structure.Length"),()=>selected.length,v=>selected.length=Math.Max(selected.kind==ShipFittingKind.Strut ? 0 : .01,v),id:"fittingLength");
            Number(group,S("Structure.Height"),()=>selected.height,v=>selected.height=Math.Max(.01,v),id:"fittingHeight");
            Button(group,S("Structure.Duplicate"),()=>Add(new[]{selected with {}}),"duplicateFitting");
            Button(group,S("Delete"),()=>{
                s.fittings=items.Where(f=>!ReferenceEquals(f,selected)).ToArray();
                activeFitting=s.fittings.FirstOrDefault();Changed();Build();
            },"deleteFitting");
        }
        if(Inspecting)return;
        var add=new Foldout{text=S("Fitting.Add"),value=items.Length==0};
        group.Add(add);
        foreach(var kind in new[]{ShipFittingKind.OpenBoat,ShipFittingKind.Launch,ShipFittingKind.Derrick,ShipFittingKind.Searchlight,ShipFittingKind.Grille,ShipFittingKind.Strut,ShipFittingKind.CowlVentilator,ShipFittingKind.Helm,ShipFittingKind.Ladder,ShipFittingKind.PedestalGun})
            Button(add,S("Fitting."+kind),()=>Add(new[]{ShipDeckFitting.Create(kind)}),"addFitting"+kind);
        if(items.Length==0)
        {
            Section(add,S("Fitting.Presets"));
            foreach(var preset in new[]{ShipStructureStyle.BoatDeck,ShipStructureStyle.FunnelGallery})
                Button(add,S("Structure.Style."+preset),()=>Add(Editing.GenerateFittings(s,preset)),"preset"+preset);
        }
    }

    void Appearance(VisualElement p)
    {
        Hint(S("Structure.ViewHint"));
        var reviewStatus=new Label();
        p.Add(reviewStatus);
        var reviewButton=Inspecting?null:Button(p,"",()=>{
            Editing.SetAppearanceReviewed(Ship.AppearanceStatus!=AppearanceReviewStatus.Reviewed);
            Build();
        },"reviewAppearance");
        void ShowReview()
        {
            var status=Ship.AppearanceStatus;
            reviewStatus.text=S("Review."+status);
            if(status==AppearanceReviewStatus.Reviewed)
                reviewStatus.text+=" · "+Ship.appearanceReviewedAtUtc.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'");
            if(reviewButton==null)return;
            reviewButton.text=S(status==AppearanceReviewStatus.Reviewed?"Review.Reopen":"Review.Mark");
            reviewButton.SetEnabled(status!=AppearanceReviewStatus.Procedural);
        }
        ShowReview();
        refresh.Add(ShowReview);
        var hide=new Toggle(S("Fitting.Hide")){name="hideFittings",value=HideFittings};
        hide.RegisterValueChangedCallback(e=>{HideFittings=e.newValue;preview.RequestRefresh();});
        p.Add(hide);
        HullEditor(p);
        var layout=Editing.StructureLayout();var selected=layout.Parts.FirstOrDefault(v=>v.StructureId==structureId);
        if(selected==null)structureId=null;
        var caption=new Label(S(Editing.CustomStructures?"Structure.CustomHint":"Structure.AutoHint"));caption.AddToClassList("yard-caption");p.Add(caption);
        if(!Editing.CustomStructures)
        {
            if(Ship.type!=ShipType.LandBattery)
            {
                var choices=Enum.GetValues(typeof(ShipLayoutTemplate)).Cast<ShipLayoutTemplate>().ToList();
                var selectedTemplate=Ship.graphicParameters?.layoutTemplate??ShipLayoutTemplate.Automatic;
                string LabelFor(ShipLayoutTemplate value)=>S("Template."+value);
                string Display(ShipLayoutTemplate value)=>value==ShipLayoutTemplate.Automatic
                    ? S("Template.Resolved",LabelFor(layout.Template)):LabelFor(value);
                var template=new PopupField<ShipLayoutTemplate>(S("Template"),choices,selectedTemplate,Display,LabelFor)
                    {name="layoutTemplate"};
                template.AddToClassList("yard-field");
                template.RegisterValueChangedCallback(e=>{
                    Editing.SetLayoutTemplate(e.newValue);
                    structureId=null;
                    preview.StopPlacement();
                    Build();
                });
                p.Add(template);
            }
            Button(p,S("Structure.Customize"),CustomizeAppearance,"customizeStructures");
        }
        if(selected==null)
        {
            if(Editing.CustomStructures)
            {
                ObserverEditor(p);
                var kinds=new[]{ShipGraphicPartKind.Deckhouse,ShipGraphicPartKind.Bridge,ShipGraphicPartKind.Funnel,ShipGraphicPartKind.Mast,ShipGraphicPartKind.Deck}.ToList();
                var type=new PopupField<ShipGraphicPartKind>(S("Structure.Type"),kinds,kinds[0],StructureKind,StructureKind){name="newStructureKind"};type.AddToClassList("yard-field");p.Add(type);
                Button(p,S("Structure.Add"),()=>{var s=Editing.AddStructure(type.value);structureId=s.objectId;Build();preview.MoveStructure(s.objectId);},"addStructure");
                Button(p,S("Structure.Reset"),()=>Confirm(S("Structure.ResetConfirm"),()=>{Editing.ResetStructures();structureId=null;preview.StopPlacement();Build();}),"resetStructures");
            }
            foreach(var part in layout.Parts.Where(v=>ShipGraphicLayoutBuilder.IsStructure(v.Kind)))
            {
                var item=Button(p,StructureName(part)+(Ship.graphicParameters?.mainBridgeId==part.StructureId&&Ship.graphicParameters?.customObserver==false?" · "+S("Structure.MainBridge"):""),()=>ActivateStructure(part.StructureId),"openStructure",true);
                item.AddToClassList("yard-structure-item");
            }
            return;
        }
        Button(p,S("Structure.Back"),()=>{structureId=null;preview.StopPlacement();Build();},"backStructure",true);
        Section(p,StructureName(selected));
        if(!Editing.CustomStructures){p.Add(new Label(S("Structure.AutoDetail",StructureKind(selected.Kind))));return;}
        var s=ActiveStructure;if(s==null)return;
        Names(p,s.name);
        refresh.Add(()=>{if(new[]{s.name.english,s.name.japanese,s.name.chineseSimplified,s.name.chineseTraditional}.All(string.IsNullOrWhiteSpace))p.Q<Label>("nameValue").text=StructureName(selected);});
        var actions=Row(p);actions.AddToClassList("yard-toolbar");
        Button(actions,S("Structure.Move"),()=>preview.MoveStructure(s.objectId),"moveStructure");
        Button(actions,S("Structure.Duplicate"),()=>{structureId=Editing.DuplicateStructure(s).objectId;preview.StopPlacement();Build();},"duplicateStructure");
        Button(actions,S("Delete"),()=>Confirm(S("Structure.DeleteConfirm"),()=>{Editing.DeleteStructure(s);structureId=null;preview.StopPlacement();Build();}),"deleteStructure");
        var kindsList=new[]{ShipGraphicPartKind.Deckhouse,ShipGraphicPartKind.Bridge,ShipGraphicPartKind.Funnel,ShipGraphicPartKind.Mast,ShipGraphicPartKind.Deck}.ToList();
        var kind=new PopupField<ShipGraphicPartKind>(S("Structure.Type"),kindsList,s.kind,StructureKind,StructureKind){name="structureKind"};kind.AddToClassList("yard-field");p.Add(kind);
        kind.RegisterValueChangedCallback(e=>Safe(()=>{s.kind=e.newValue;if(!ShipGraphicLayoutBuilder.CanBeBridge(s.kind))s.halfOutline=null;s.style=ShipStructureStyle.Standard;if(Ship.graphicParameters.mainBridgeId==s.objectId&&!ShipGraphicLayoutBuilder.CanBeBridge(s.kind))Ship.graphicParameters.mainBridgeId="";Changed();Build();}));
        bool shapedDeck=s.kind==ShipGraphicPartKind.Deck && s.halfOutline!=null;
        if(shapedDeck || (s.kind!=ShipGraphicPartKind.Deck && (!ShipGraphicLayoutBuilder.CanBeBridge(s.kind)||s.halfOutline==null)))
        {
            var special=s.kind switch{ShipGraphicPartKind.Bridge=>ShipStructureStyle.ClosedBridge,ShipGraphicPartKind.Funnel=>ShipStructureStyle.RoundFunnel,ShipGraphicPartKind.Mast=>ShipStructureStyle.TripodMast,_=>ShipStructureStyle.BeveledDeckhouse};
            string standard=s.halfOutline!=null?"CustomOutline":s.kind.ToString();
            string StyleLabel(ShipStructureStyle style)=>S("Structure.Style."+(style==ShipStructureStyle.Standard?standard:style.ToString()));
            var styles=new List<ShipStructureStyle>{ShipStructureStyle.Standard};
            if(shapedDeck)styles.Add(ShipStructureStyle.Turtleback);
            else if(s.halfOutline==null)styles.Add(special);
            if(s.kind==ShipGraphicPartKind.Mast)styles.Add(ShipStructureStyle.PoleMast);
            var style=new PopupField<ShipStructureStyle>(S("Structure.Style"),styles,styles.Contains(s.style)?s.style:ShipStructureStyle.Standard,StyleLabel,StyleLabel){name="structureStyle"};style.AddToClassList("yard-field");p.Add(style);
            style.RegisterValueChangedCallback(e=>{s.style=e.newValue;Changed();Build();});
        }
        if(ShipGraphicLayoutBuilder.CanBeBridge(s.kind))
        {
            var materials=Enum.GetValues(typeof(ShipTopMaterial)).Cast<ShipTopMaterial>().ToList();
            var automatic=selected with { TopMaterial=ShipTopMaterial.Automatic };
            string MaterialLabel(ShipTopMaterial value) => value==ShipTopMaterial.Automatic
                ? S("TopMaterial.Automatic",S("TopMaterial."+automatic.EffectiveTopMaterial))
                : S("TopMaterial."+value);
            var material=new RadioButtonGroup(S("TopMaterial"),materials.Select(MaterialLabel).ToList())
                { name="topMaterial", value=materials.IndexOf(s.topMaterial) };
            material.SetEnabled(!Inspecting);
            material.RegisterValueChangedCallback(e=>{
                if(e.newValue<0 || e.newValue>=materials.Count)return;
                s.topMaterial=materials[e.newValue];Changed();
            });
            p.Add(material);
            OutlineEditor(p,s);
            var main=new Toggle(S("Structure.MainBridge")){name="mainBridge",value=Ship.graphicParameters.mainBridgeId==s.objectId&&!Ship.graphicParameters.customObserver};p.Add(main);
            if(Ship.graphicParameters.mainBridgeId==s.objectId)ObserverEditor(p);
            main.RegisterValueChangedCallback(e=>{if(e.newValue)Editing.SetMainBridge(s);else Ship.graphicParameters.mainBridgeId="";Changed();Build();});
        }
        Section(p,S("Structure.Dimensions"));
        double Beam()=>Ship.beamFoot*.3048;double Length()=>Ship.lengthFoot*.3048;
        bool sectional=s.kind==ShipGraphicPartKind.Mast && s.mastSections is {Length:>0};
        if(!sectional)Number(p,S("Structure.Width"),()=>s.width*Beam(),v=>s.width=Math.Max(.01,v)/Beam(),id:"structureWidth");
        if(s.kind==ShipGraphicPartKind.Deck)
        {
            Number(p,S("Structure.Start"),()=>(s.y-s.length/2)*100,v=>{var end=s.y+s.length/2;var start=Math.Min(end-.001,v/100);s.y=(start+end)/2;s.length=end-start;},signed:true,id:"structureStart");
            Number(p,S("Structure.End"),()=>(s.y+s.length/2)*100,v=>{var start=s.y-s.length/2;var end=Math.Max(start+.001,v/100);s.y=(start+end)/2;s.length=end-start;},signed:true,id:"structureEnd");
        }
        else if(!sectional && s.style!=ShipStructureStyle.RoundFunnel)Number(p,S("Structure.Length"),()=>s.length*Length(),v=>s.length=Math.Max(.01,v)/Length(),id:"structureLength");
        if(!sectional)Number(p,S("Structure.Height"),()=>s.height,v=>s.height=Math.Max(.01,v),id:"structureHeight");
        if(s.kind==ShipGraphicPartKind.Bridge && s.halfOutline==null)Number(p,S("Structure.WingWidth"),()=>(s.wingWidth>0?s.wingWidth:s.width)*Beam(),v=>s.wingWidth=Math.Max(.01,v)/Beam(),id:"structureWingWidth");
        if(s.kind==ShipGraphicPartKind.Mast && s.yards is not {Length:>0})Number(p,S("Structure.Crossbar"),()=>(s.crossbarWidth>0?s.crossbarWidth:.45)*Beam(),v=>s.crossbarWidth=Math.Max(.01,v)/Beam(),id:"structureCrossbar");
        if(s.kind==ShipGraphicPartKind.Funnel || (s.kind==ShipGraphicPartKind.Mast && s.style==ShipStructureStyle.PoleMast))
            Number(p,S("Structure.Rake"),()=>s.rakeDegrees,v=>s.rakeDegrees=Math.Clamp(v,-45,45),signed:true,id:"structureRake");
        if(s.kind==ShipGraphicPartKind.Mast)MastEditor(p,s,Beam());
        Section(p,S("Structure.Position"));
        var parents=new List<string>{"@deck","@water"};parents.AddRange(Ship.graphicParameters.structures.Where(v=>Editing.CanAttachStructure(s,v)).Select(v=>v.objectId));
        string ParentName(string id)=>id=="@deck"?S("Structure.MainDeck"):id=="@water"?S("Structure.Waterline"):StructureName(layout.Parts.First(v=>v.StructureId==id));
        var current=string.IsNullOrEmpty(s.parentId)?s.attachedToDeck?"@deck":"@water":s.parentId;
        var attachment=new PopupField<string>(S("Structure.AttachedTo"),parents,parents.Contains(current)?current:"@deck",ParentName,ParentName){name="structureParent"};attachment.AddToClassList("yard-field");p.Add(attachment);
        attachment.RegisterValueChangedCallback(e=>Safe(()=>{Editing.AttachStructure(s,Editing.Structure(e.newValue),e.newValue!="@water");Changed();Build();}));
        Number(p,S("Structure.X"),()=>s.x*100,v=>s.x=v/100,signed:true,id:"structureX");
        Number(p,S("Structure.Y"),()=>s.y*100,v=>s.y=v/100,signed:true,id:"structureY");
        Number(p,S(string.IsNullOrEmpty(s.parentId)&&!s.attachedToDeck?"Structure.Z":"Structure.Offset"),()=>s.z,v=>s.z=v,signed:true,id:"structureZ");
        if(s.attachedToDeck||!string.IsNullOrEmpty(s.parentId))Button(p,S("Structure.SnapSupport"),()=>{s.z=0;Changed();},"snapStructureSupport");
        var snap=new Toggle(S("Structure.SnapCenter")){name="structureSnap",value=StructureSnap};p.Add(snap);snap.RegisterValueChangedCallback(e=>StructureSnap=e.newValue);
        var symmetric=new Toggle(S("Structure.Mirror")){name="structureSymmetric",value=Editing.StructurePartner(s)!=null};p.Add(symmetric);
        symmetric.RegisterValueChangedCallback(e=>Safe(()=>{if(refreshing)return;Editing.SetStructureSymmetry(s,e.newValue);Changed();Build();}));
        refresh.Add(()=>{symmetric.SetValueWithoutNotify(Editing.StructurePartner(s)!=null);symmetric.SetEnabled(Editing.StructurePartner(s)!=null||Math.Abs(Editing.StructurePart(s.objectId).X)>.0001);});
        if(ShipGraphicLayoutBuilder.CanBeBridge(s.kind)||s.kind==ShipGraphicPartKind.Mast||s.fittings?.Length>0)FittingEditor(p,s);
        foreach(var field in p.Query<DoubleField>().ToList())field.formatString="0.###";
        var help=new Label(S("Structure.PositionHint"));help.AddToClassList("yard-caption");p.Add(help);
    }
}
}
