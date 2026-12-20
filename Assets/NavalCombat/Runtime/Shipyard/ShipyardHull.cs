using NavalCombat.Application;
using UnityEngine.UIElements;
using Color = UnityEngine.Color;
using Vector2 = UnityEngine.Vector2;

namespace NavalCombat.Unity
{
public sealed partial class ShipyardController
{
    bool hullOpen;
    int hullIndex=1;

    void HullEditor(VisualElement parent)
    {
        var group=new Foldout {name="hullOutline",text=S("Hull.Title"),value=hullOpen};
        group.RegisterValueChangedCallback(e=>{if(e.target==group)hullOpen=e.newValue;});
        parent.Add(group);
        var g=Ship.graphicParameters;
        if(Ship.type!=NavalCombatCore.ShipType.LandBattery)
        {
            var materials=Enum.GetValues(typeof(ShipTopMaterial)).Cast<ShipTopMaterial>().Where(m=>m!=ShipTopMaterial.Automatic).ToList();
            var current=(g??Ship.AutomaticHull()).hullDeckMaterial;
            string LabelMaterial(ShipTopMaterial m)=>S("TopMaterial."+m);
            var material=new PopupField<ShipTopMaterial>(S("TopMaterial"),materials,
                materials.Contains(current)?current:ShipTopMaterial.WoodDeck,LabelMaterial,LabelMaterial){name="hullDeckMaterial"};
            material.SetEnabled(!Inspecting);
            material.RegisterValueChangedCallback(e=>{
                Ship.graphicParameters??=Ship.AutomaticHull();
                Ship.graphicParameters.hullDeckMaterial=e.newValue;Changed();
            });
            group.Add(material);
        }
        if(!ShipHullOutline.Valid(g?.hullHalfOutline))
        {
            group.Add(new Label(S(g?.hullHalfOutline==null?"Hull.Auto":"Hull.Invalid")));
            Button(group,S("Hull.Customize"),()=>{
                var layout=Editing.StructureLayout();
                Ship.graphicParameters??=Ship.AutomaticHull();
                var half=layout.Hull.Take(layout.Hull.Count/2+1).ToArray();
                var controls=half.Where((v,i)=>i==1||i%4==0||i>=half.Length-2)
                    .Select(v=>new OutlineStation(Math.Abs(v.X),v.Y)).ToArray();
                controls[0]=new(0,-.5);controls[^1]=new(0,.5);
                Ship.graphicParameters.hullHalfOutline=controls;
                hullIndex=controls.Length/2;Changed();Build();
            },"customizeHull");
            return;
        }
        var path=g.hullHalfOutline;
        var curve=new ShipHullOutline(path);
        var dims=ShipGraphicLayoutBuilder.Dimensions(ShipClassPlaceholderRenderAdapter.CreateRenderInput(Ship));
        hullIndex=Math.Clamp(hullIndex,1,path.Length-2);
        var pad=new VisualElement{name="hullPlan"};
        pad.style.height=128;pad.style.flexShrink=0;pad.style.backgroundColor=new Color(.10f,.15f,.18f);
        group.Add(pad);
        Vector2 Size()=>new(Math.Max(1,pad.contentRect.width-20),pad.contentRect.height-20);
        Vector2 Point(OutlineStation a,int side)=>new(10+Size().x*(float)(a.y+.5),10+Size().y*(float)(.5+side*a.x));
        pad.generateVisualContent+=ctx=>{
            var painter=ctx.painter2D;
            painter.lineWidth=2;painter.strokeColor=Color.white;painter.fillColor=new Color(.29f,.48f,.57f);
            painter.BeginPath();painter.MoveTo(Point(path[0],1));
            foreach(var v in curve.Samples.Skip(1))painter.LineTo(Point(v,1));
            foreach(var v in curve.Samples.Reverse().Skip(1))painter.LineTo(Point(v,-1));
            painter.ClosePath();painter.Fill();painter.Stroke();
            for(int i=1;i<path.Length-1;++i)
            foreach(int side in new[]{-1,1})
            {
                painter.fillColor=i==hullIndex?Color.yellow:Color.white;
                painter.BeginPath();painter.Arc(Point(path[i],side),i==hullIndex?4:2,0,360);painter.Fill();
            }
        };
        var hint=new Label(S("Hull.Hint"));hint.style.whiteSpace=WhiteSpace.Normal;group.Add(hint);
        var nav=Row(group);
        var count=new Label();
        void Select(int i)
        {
            hullIndex=Math.Clamp(i,1,path.Length-2);
            count.text=$"{hullIndex} / {path.Length-2}";
            pad.MarkDirtyRepaint();
        }
        var distance=new DoubleField(S("Hull.Distance")){name="hullDistance",formatString="0.###",isDelayed=true};
        var width=new DoubleField(S("Hull.Width")){name="hullBreadth",formatString="0.###",isDelayed=true};
        void Show(int i)
        {
            Select(i);
            distance.SetValueWithoutNotify((path[hullIndex].y+.5)*dims.Length);
            width.SetValueWithoutNotify(path[hullIndex].x*dims.Beam);
        }
        Button(nav,"‹",()=>Show(hullIndex-1),"prevHull",browse:true);
        nav.Add(count);
        Button(nav,"›",()=>Show(hullIndex+1),"nextHull",browse:true);
        distance.AddToClassList("yard-field");width.AddToClassList("yard-field");
        group.Add(distance);group.Add(width);
        Show(hullIndex);
        bool Commit(OutlineStation[] points,int index)
        {
            if(!ShipHullOutline.Valid(points)){Hint(S("Hull.Limits"));Show(hullIndex);return false;}
            g.hullHalfOutline=path=points;curve=new ShipHullOutline(path);
            Show(index);Changed();return true;
        }
        void Move(double x,double y)
        {
            var points=path.ToArray();
            points[hullIndex]=new(x,y);
            Commit(points,hullIndex);
        }
        bool Insert(double y)
        {
            var points=path.ToList();
            int i=points.FindIndex(v=>v.y>y);
            if(i<1)return false;
            points.Insert(i,new(curve.Breadth(y),y));
            return Commit(points.ToArray(),i);
        }
        void Remove()=>Commit(path.Where((v,i)=>i!=hullIndex).ToArray(),hullIndex);
        pad.RegisterCallback<PointerDownEvent>(e=>{
            if(e.button>1)return;
            Vector2 pos=e.localPosition;
            int side=pos.y>=pad.contentRect.height/2?1:-1;
            float Gap(int i)=>Vector2.Distance(Point(path[i],side),pos);
            int nearest=Enumerable.Range(1,path.Length-2).OrderBy(Gap).First();
            if(Gap(nearest)<7)Show(nearest);
            else
            {
                double y=(pos.x-10)/Size().x-.5;
                if(Inspecting||e.button!=0||Vector2.Distance(Point(new(curve.Breadth(y),y),side),pos)>7||!Insert(y))return;
            }
            e.StopPropagation();
            if(Inspecting)return;
            if(e.button==1)Remove();else pad.CapturePointer(e.pointerId);
        });
        if(Inspecting)return;
        pad.RegisterCallback<PointerMoveEvent>(e=>{
            if(!pad.HasPointerCapture(e.pointerId))return;
            double x=Math.Min(.5,Math.Abs((e.localPosition.y-10)/Size().y-.5));
            if(path[hullIndex].x==.5&&path.Count(v=>v.x==.5)==1)x=.5;
            Move(x,(e.localPosition.x-10)/Size().x-.5);
            e.StopPropagation();
        });
        pad.RegisterCallback<PointerUpEvent>(e=>pad.ReleasePointer(e.pointerId));
        distance.RegisterValueChangedCallback(e=>Move(path[hullIndex].x,e.newValue/dims.Length-.5));
        width.RegisterValueChangedCallback(e=>Move(Math.Abs(e.newValue-dims.Beam*.5)<.0005?.5:e.newValue/dims.Beam,path[hullIndex].y));
        var actions=Row(group);
        Button(actions,S("Hull.Insert"),()=>Insert((path[hullIndex].y+path[hullIndex+1].y)*.5),"insertHull");
        Button(actions,S("Delete"),Remove,"deleteHull");
        Button(group,S("Hull.Reset"),()=>Confirm(S("Hull.Confirm"),()=>{g.hullHalfOutline=null;Changed();Build();}),"resetHull");
    }
}
}
