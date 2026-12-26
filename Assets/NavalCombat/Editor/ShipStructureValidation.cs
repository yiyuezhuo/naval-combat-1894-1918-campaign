using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NavalCombat.Application.Editing;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity.Editor
{
public static class ShipStructureValidation
{
    public static async Task<string> Run()
    {
        var yard=UnityEngine.Object.FindAnyObjectByType<ShipyardController>();
        if(yard==null||!yard.Ready)throw new Exception("ShipClassEditor must be running.");
        var root=yard.GetComponent<UIDocument>().rootVisualElement;var preview=yard.GetComponent<ShipyardPreview>();var tabs=root.Q<TabView>("parameterTabs");
        var original=ShipClassEditing.Copy(yard.Editing.Ship);var dirty=yard.Editing.Dirty;var culture=NavalText.Instance.Culture;var catalog=yard.Catalog;
        var temporary=Path.Combine(Path.GetTempPath(),"ship-structure-"+Guid.NewGuid()+".xml");File.WriteAllText(temporary,YYZ.XmlUtils.ToXML(catalog.Classes));
        var results=new List<string>();
        void Check(bool condition,string label){if(!condition)throw new Exception(label);results.Add(label);}
        void Call(string name)=>typeof(ShipyardController).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(yard,null);
        void Click(Button button){if(button==null)throw new Exception("Missing button");button.Focus();using var e=NavigationSubmitEvent.GetPooled();button.SendEvent(e);}
        void ClickId(string id)=>Click(root.Q<Button>(id));
        void Tab(string name){tabs.selectedTabIndex=tabs.Query<Tab>().ToList().FindIndex(t=>t.name==name);}
        object Field(string name)=>typeof(ShipyardPreview).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(preview);
        MeshRenderer Vessel()=>((GameObject)Field("modelRoot")).GetComponent<MeshRenderer>();
        MaterialPropertyBlock Shading()
        {
            var block=new MaterialPropertyBlock();
            Vessel().GetPropertyBlock(block);
            return block;
        }
        var camera=(Camera)Field("cameraView");var viewport=root.Q<Image>("shipViewport");
        Vector3 World(ShipGraphicPart p)=>new((float)(p.X*yard.Editing.Ship.beamFoot*.3048),(float)p.Z,(float)(p.Y*yard.Editing.Ship.lengthFoot*.3048));
        Vector2 Panel(Vector3 point){var v=camera.WorldToViewportPoint(point);return viewport.LocalToWorld(new Vector2(v.x*viewport.contentRect.width,(1-v.y)*viewport.contentRect.height));}
        void Down(Vector2 p){using var e=PointerDownEvent.GetPooled(new Event{type=EventType.MouseDown,button=0,mousePosition=p});viewport.SendEvent(e);}
        void Up(Vector2 p){using var e=PointerUpEvent.GetPooled(new Event{type=EventType.MouseUp,button=0,mousePosition=p});viewport.SendEvent(e);}
        void Move(Vector2 p){using var e=PointerMoveEvent.GetPooled(new Event{type=EventType.MouseDrag,button=0,mousePosition=p});viewport.SendEvent(e);}
        bool Tint()=>((Mesh)Field("mesh")).colors.Any(c=>Math.Abs(c.r-.2f)<.001&&Math.Abs(c.g-.95f)<.001&&Math.Abs(c.b-.85f)<.001);
        string Plan()=>Convert.ToBase64String(((Texture2D)root.Q<Image>("shipPlan").image).GetRawTextureData());
        async Task<ShipGraphicStructure> Add(ShipGraphicPartKind kind)
        {
            if(root.Q<Button>("backStructure")!=null)ClickId("backStructure");
            root.Q<PopupField<ShipGraphicPartKind>>("newStructureKind").value=kind;ClickId("addStructure");await Task.Delay(160);preview.StopPlacement();return yard.ActiveStructure;
        }
        try
        {
            typeof(ShipyardController).GetProperty("Catalog").SetValue(yard,new ShipClassFile(temporary));
            yard.Editing.New();
            var battery=yard.Editing.AddBattery();yard.Editing.AddMount(battery,NavalCombatCore.MountLocation.Forward,false);
            yard.Editing.AddMount(null,NavalCombatCore.MountLocation.After,false);
            Tab("General");Call("Build");preview.TopView();await Task.Delay(160);
            var xml=YYZ.XmlUtils.ToXML(yard.Editing.Ship);var isDirty=yard.Editing.Dirty;
            var layout=yard.Editing.StructureLayout();
            var material=Vessel().sharedMaterial;
            var shading=Shading();
            Check(material.shader==Resources.Load<Shader>("Naval/ShipVertexColor")&&material.GetFloat("_Style")==0&&material.GetVector("_NavalSunDirection").y>0,
                "The shipyard uses the battle colour shader in daylight");
            Check(Math.Abs(shading.GetFloat("_Freeboard")-layout.Freeboard)<.001&&shading.GetFloat("_ShadeCount")>0,
                "The preview receives the hull height and deck shadow volumes");
            var bridge=layout.Parts.Single(p=>p.StructureId==layout.MainBridgeId);
            var point=Panel(World(bridge)+Vector3.up*(float)bridge.Height);Down(point);Up(point);await Task.Delay(160);
            Check(tabs.activeTab.name=="Appearance"&&yard.ActiveStructureId==bridge.StructureId,"Clicking an automatic structure enters its Appearance details");
            Check(Tint(),"Selected structures are highlighted in the model");
            Check(YYZ.XmlUtils.ToXML(yard.Editing.Ship)==xml&&yard.Editing.Dirty==isDirty,"Inspecting automatic structures does not alter ship data");
            ClickId("customizeStructures");await Task.Delay(160);
            Check(yard.Editing.CustomStructures&&yard.ActiveStructure?.objectId==yard.Editing.Ship.graphicParameters.mainBridgeId,"Customize preserves the selected navigating station and enables its fields");
            Check(yard.Editing.Ship.graphicParameters.mounts.Count==0,"Customizing structures creates no weapon position overrides");
            var selected=yard.ActiveStructure;
            yard.Editing.Ship.graphicParameters.customObserver=true;yard.ActivateStructure(selected.objectId);
            Check(!root.Q<Toggle>("mainBridge").value,"An archival custom observer is not mislabeled as following the main bridge");
            root.Q<Toggle>("mainBridge").value=true;
            Check(!yard.Editing.Ship.graphicParameters.customObserver,"Selecting the main bridge replaces the archival observer override");
            // Also exercise the optional conventional bridge style offered by the editor.
            await Add(ShipGraphicPartKind.Bridge);
            var planBefore=Plan();var vertexCount=((Mesh)Field("mesh")).vertexCount;
            root.Q<PopupField<ShipStructureStyle>>("structureStyle").value=ShipStructureStyle.ClosedBridge;await Task.Delay(160);
            Check(((Mesh)Field("mesh")).vertexCount>vertexCount&&Plan()!=planBefore,"Enclosed bridge changes both 3D geometry and the 2D plan");
            yard.ActivateStructure(selected.objectId);
            ClickId("setName");root.Q<TextField>("english").value="Forward bridge";root.Q<TextField>("chineseSimplified").value="前舰桥";ClickId("dialogConfirm");
            foreach(var language in NavalText.Cultures)
            {
                NavalText.Instance.SetLanguage(language);await Task.Delay(100);
                Check(tabs.activeTab.label==ShipyardController.S("Tab.Appearance")&&!root.Q<Button>("backStructure").text.StartsWith("Ui."),language+" localizes Appearance controls");
            }
            NavalText.Instance.SetLanguage("zh-CN");await Task.Delay(100);
            Check(root.Q<Label>("nameValue").text=="前舰桥","Part names use the current language and the shared Set dialog");
            var support=await Add(ShipGraphicPartKind.Deckhouse);root.Q<DoubleField>("structureHeight").value=6;
            root.Q<PopupField<ShipStructureStyle>>("structureStyle").value=ShipStructureStyle.BeveledDeckhouse;await Task.Delay(160);
            Check(Shading().GetFloat("_ShadeCount")>shading.GetFloat("_ShadeCount"),"New structures update deck shadows in the preview");
            var funnel=await Add(ShipGraphicPartKind.Funnel);
            root.Q<PopupField<string>>("structureParent").value=support.objectId;ClickId("snapStructureSupport");
            Check(Math.Abs(yard.Editing.StructurePart(funnel.objectId).Z-yard.Editing.StructurePart(support.objectId).Z-support.height)<.001,"Attachment control places the funnel on its support surface");
            planBefore=Plan();root.Q<DoubleField>("structureRake").value=25;await Task.Delay(160);
            Check(Plan()!=planBefore,"Funnel rake updates the top plan");
            root.Q<PopupField<ShipStructureStyle>>("structureStyle").value=ShipStructureStyle.RoundFunnel;await Task.Delay(160);
            Check(root.Q<DoubleField>("structureLength")==null,"Round funnel uses a diameter rather than two independent axes");
            root.Q<DoubleField>("structureX").value=20;root.Q<Toggle>("structureSymmetric").value=true;await Task.Delay(160);
            var mate=yard.Editing.StructurePartner(funnel);Check(mate!=null,"Symmetry control creates a linked opposite part");
            root.Q<DoubleField>("structureHeight").value=10;Check(mate.height==10,"Editing a part updates its linked mirror immediately");
            yard.ActivateStructure(support.objectId);ClickId("moveStructure");await Task.Delay(160);
            var childBefore=yard.Editing.StructurePart(funnel.objectId);var position=World(yard.Editing.StructurePart(support.objectId));
            float handle=Mathf.Max(6,(float)yard.Editing.Ship.lengthFoot*.3048f*.09f);
            var start=Panel(position+Vector3.forward*handle*.7f);var end=Panel(position+Vector3.forward*(handle*.7f+3));Down(start);Move(start);
            Check(Vector3.Distance(World(yard.Editing.StructurePart(support.objectId)),position)<.001,"Starting a drag on an armed ship preserves the structure's world position");
            float maximumError=0;
            for(int i=1;i<=12;i++)
            {
                Move(Vector2.Lerp(start,end,i/12f));await Task.Delay(20);
                maximumError=Mathf.Max(maximumError,Vector3.Distance(World(yard.Editing.StructurePart(support.objectId)),position+Vector3.forward*(3*i/12f)));
            }
            Up(end);await Task.Delay(160);
            Check(maximumError<.02,"Continuous structure dragging on an armed ship follows the pointer without accumulated jumps");
            Check(Math.Abs(yard.Editing.StructurePart(funnel.objectId).Y-childBefore.Y)>.001,"Dragging the structure gizmo moves attached parts with their support");
            preview.StopPlacement();
            var mast=await Add(ShipGraphicPartKind.Mast);vertexCount=((Mesh)Field("mesh")).vertexCount;
            root.Q<PopupField<ShipStructureStyle>>("structureStyle").value=ShipStructureStyle.TripodMast;await Task.Delay(160);
            Check(((Mesh)Field("mesh")).vertexCount>vertexCount,"Tripod mast creates additional 3D supports");
            root.Q<PopupField<ShipStructureStyle>>("structureStyle").value=ShipStructureStyle.PoleMast;await Task.Delay(160);
            planBefore=Plan();var upright=((Mesh)Field("mesh")).vertices;
            root.Q<DoubleField>("structureRake").value=12;await Task.Delay(160);
            Check(yard.Editing.StructurePart(mast.objectId).LongitudinalSlope<0 && !upright.SequenceEqual(((Mesh)Field("mesh")).vertices) && Plan()!=planBefore,"Aft rake moves a pole mast in the model and on the top plan");
            ClickId("mastSectionsAdd");
            root.Q<DoubleField>("mastSectionHeight").value=14;
            root.Q<DoubleField>("mastBottom").value=.86;
            root.Q<DoubleField>("mastTop").value=.56;
            ClickId("mastSectionsAdd");
            root.Q<DoubleField>("mastSectionHeight").value=9;
            root.Q<DoubleField>("mastTop").value=.23;
            ClickId("mastSectionsLower");
            Check(mast.mastSections[0].height==9,"Mast sections can change order");
            ClickId("mastSectionsRaise");
            var stepped=yard.Editing.StructurePart(mast.objectId);
            Check(stepped.Height==23 && stepped.MastSections[0].height==14 && stepped.MastSections[1].topDiameter==.23,
                "Section heights stack from the foot and retain the taper");
            ClickId("yardsAdd");
            root.Q<DoubleField>("yardHeight").value=12;
            root.Q<DoubleField>("yardSpan").value=17;
            root.Q<DoubleField>("yardDiameter").value=.38;
            root.Q<DoubleField>("yardTip").value=.2;
            await Task.Delay(180);
            planBefore=Plan();upright=((Mesh)Field("mesh")).vertices;
            ClickId("yardsCopy");
            root.Q<DoubleField>("yardHeight").value=20;
            root.Q<DoubleField>("yardSpan").value=11;
            root.Q<DoubleField>("yardAngle").value=24;
            root.Q<PopupField<int>>("yardsIndex").value=0;
            Check(root.Q<DoubleField>("yardHeight").value==12 && ReferenceEquals(yard.ActiveMastItem,mast.yards[0]),
                "Choosing a yard selects the matching spar for editing and highlighting");
            ClickId("riggingAdd");
            root.Q<DoubleField>("lineY1").value=-4;
            root.Q<DoubleField>("lineZ2").value=21;
            root.Q<DoubleField>("lineSag").value=.6;
            ClickId("riggingCopy");ClickId("riggingDelete");
            await Task.Delay(200);
            var caption=root.Q<Foldout>("rigging").Q<Label>(className:"unity-foldout__text");
            Check(caption!=null && caption.parent.worldBound.width>100 && caption.worldBound.xMax<=caption.parent.worldBound.xMax+1,
                "Mast list captions have space beside the foldout arrow");
            var rigged=yard.Editing.StructurePart(mast.objectId);
            var stay=rigged.Rigging.Single();
            Check(rigged.Yards.Length==2 && rigged.Yards[0].height==12 && rigged.Yards[1].Tip(1,0).Y<0 &&
                Math.Abs(stay.Point(.5,0).Z-9.9)<.0001 && !upright.SequenceEqual(((Mesh)Field("mesh")).vertices) && Plan()!=planBefore,
                "Independent yards and a sagging stay update the mesh and plan");
            var detailedCount=((Mesh)Field("mesh")).vertexCount;
            root.Q<Toggle>("hideFittings").value=true;await Task.Delay(180);
            Check(((Mesh)Field("mesh")).vertexCount<detailedCount && mast.rigging.Length==1,
                "Hiding fittings removes the line geometry and keeps the authored stay");
            root.Q<Toggle>("hideFittings").value=false;
            var clone=yard.Editing.DuplicateStructure(mast);
            clone.x=.25;
            yard.Editing.SetStructureSymmetry(clone,true);
            var opposite=yard.Editing.StructurePartner(clone);
            Check(opposite.yards[1].angle==-24 && opposite.rigging[0].x1==-stay.x1 &&
                !ReferenceEquals(opposite.mastSections[0],clone.mastSections[0]),"Mirrored masts have separate sections and reflected yards and stays");
            clone.mastSections[0].height=1;
            Check(yard.Editing.StructurePart(clone.objectId).Yards is {Length:0} && mast.mastSections[0].height==14,
                "Shortening a duplicate hides out-of-range yards without changing the original");
            yard.Editing.DeleteStructure(clone);
            var deck=await Add(ShipGraphicPartKind.Deck);
            Check(yard.Editing.CanAttachStructure(deck,mast),"A fighting top can be attached to a mast");
            Check(root.Q<DoubleField>("structureStart")!=null&&root.Q<DoubleField>("structureEnd")!=null,"Raised decks expose fore and aft extent controls");
            yard.ActivateStructure(selected.objectId);root.Q<Toggle>("mainBridge").value=true;
            ClickId("saveClass");await Task.Delay(100);Check(!yard.Editing.Dirty,"Custom appearance saves through the runtime file service");
            var loaded=new ShipClassFile(temporary).Classes.Single(s=>s.objectId==yard.Editing.Ship.objectId);
            var loadedFunnel=loaded.graphicParameters.structures.Single(s=>s.objectId==funnel.objectId);
            Check(loaded.graphicParameters.structures.Single(s=>s.objectId==mast.objectId).rakeDegrees==12,"Pole mast rake survives a shipyard save and reload");
            var savedMast=loaded.graphicParameters.structures.Single(s=>s.objectId==mast.objectId);
            Check(savedMast.mastSections.SequenceEqual(mast.mastSections) && savedMast.yards.SequenceEqual(mast.yards)
                && savedMast.rigging.SequenceEqual(mast.rigging),"Mast sections, yards and rigging survive a shipyard save");
            Check(loadedFunnel.parentId==support.objectId&&loadedFunnel.mirrorId==mate.objectId&&loadedFunnel.style==ShipStructureStyle.RoundFunnel&&loaded.graphicParameters.mainBridgeId==selected.objectId,"Saved XML retains attachment, symmetry, styles and main bridge");
            yard.ActivateStructure(support.objectId);childBefore=yard.Editing.StructurePart(funnel.objectId);ClickId("deleteStructure");Click(root.Q<VisualElement>("modalActions").Query<Button>().ToList().First());await Task.Delay(160);
            var childAfter=yard.Editing.StructurePart(funnel.objectId);
            Check(childAfter.X==childBefore.X&&childAfter.Y==childBefore.Y&&childAfter.Z==childBefore.Z&&funnel.parentId=="","Deleting a support through the UI preserves attached parts in place");
            ClickId("resetStructures");Click(root.Q<VisualElement>("modalActions").Query<Button>().ToList().First());await Task.Delay(160);
            Check(!yard.Editing.CustomStructures&&root.Q<Button>("customizeStructures")!=null,"Restore automatic replaces custom structures and returns to the automatic list");
            Check(!Tint()&&yard.LastError==null,"Returning to the list clears highlighting without runtime errors");

            // Both long edges of this roof run exactly parallel to the ship's Y axis.
            var roof=yard.Editing.AddStructure(ShipGraphicPartKind.Deckhouse);
            roof.halfOutline=new OutlineStation[]{new(.5,-.5),new(.5,.5)};
            roof.roofRail=true;
            yard.ActivateStructure(roof.objectId);await Task.Delay(160);
            var collider=(MeshCollider)((Dictionary<Collider,string>)Field("structureColliders"))
                .Single(pair=>pair.Value==roof.objectId).Key;
            bool Finite(Vector3 v)=>float.IsFinite(v.x)&&float.IsFinite(v.y)&&float.IsFinite(v.z);
            Check(collider.sharedMesh.vertexCount>0&&collider.sharedMesh.vertices.All(Finite)&&
                ((Mesh)Field("mesh")).vertices.All(Finite),"Roof rails generate finite display and pick vertices");
            var bounds=collider.bounds;
            Check(collider.Raycast(new Ray(bounds.center+Vector3.up*(bounds.extents.y+1),Vector3.down),
                out _,bounds.size.y+2),"A roof with longitudinal rails remains selectable");
        }
        finally
        {
            typeof(ShipyardController).GetProperty("Catalog").SetValue(yard,catalog);
            Call("Close");preview.StopPlacement();yard.Editing.Open(original);if(dirty)yard.Editing.Changed();Tab("General");NavalText.Instance.SetLanguage(culture);Call("Build");
            File.Delete(temporary);if(File.Exists(temporary+".bak"))File.Delete(temporary+".bak");
        }
        var report="PASS\n"+string.Join("\n",results);Directory.CreateDirectory(".artifacts");File.WriteAllText(".artifacts/ship-structure-validation.txt",report);return report;
    }
}
}
