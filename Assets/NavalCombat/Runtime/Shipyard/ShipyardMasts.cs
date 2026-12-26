using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class ShipyardController
{
    object activeMastItem;
    public object ActiveMastItem=>activeMastItem;

    // Keep only the selected item's fields in the tree, even on ships with many stays.
    void MastList<T>(VisualElement parent,string id,T[] source,Action<T[]> set,Func<T> create,
        Func<T,T> copy,Func<T,string> describe,Action<VisualElement,T> fields) where T:class
    {
        var items=source??Array.Empty<T>();
        int index=Array.FindIndex(items,v=>ReferenceEquals(v,activeMastItem));
        var group=new Foldout{name=id,text=S("Mast."+id)+" ("+items.Length+")",value=index>=0};
        parent.Add(group);
        void Commit(T[] next,int select)
        {
            set(next.Length==0?null:next);
            activeMastItem=next.Length==0?null:next[Math.Clamp(select,0,next.Length-1)];
            Changed();
            Build();
        }
        void Insert(T item,int at)
        {
            var list=items.ToList();
            list.Insert(at,item);
            Commit(list.ToArray(),at);
        }
        var actions=Row(group);
        actions.AddToClassList("yard-toolbar");
        Button(actions,S("Mast.Add"),()=>Insert(create(),items.Length),id+"Add");
        if(items.Length==0)return;
        index=Math.Max(0,index);
        var selected=items[index];
        group.RegisterValueChangedCallback(e=>{
            if(e.target!=group)return;
            if(e.newValue)activeMastItem=selected;
            else if(ReferenceEquals(activeMastItem,selected))activeMastItem=null;
        });
        group.RegisterCallback<FocusInEvent>(_=>{if(group.value)activeMastItem=selected;});
        Button(actions,S("Structure.Duplicate"),()=>Insert(copy(selected),index+1),id+"Copy");
        Button(actions,S("Delete"),()=>Commit(items.Where((_,i)=>i!=index).ToArray(),index),id+"Delete");

        string Caption(int i)=>$"{i+1} · {describe(items[i])}";
        var choice=new PopupField<int>(Enumerable.Range(0,items.Length).ToList(),defaultIndex:index,formatSelectedValueCallback:Caption,formatListItemCallback:Caption){name=id+"Index"};
        choice.AddToClassList("yard-field");
        group.Add(choice);
        choice.RegisterValueChangedCallback(e=>{activeMastItem=items[e.newValue];Build();});
        refresh.Add(()=>choice.SetValueWithoutNotify(index));
        if(items.Length>1 && selected is ShipMastSection)
        {
            var order=Row(group);
            order.AddToClassList("yard-toolbar");
            void Move(int to)
            {
                var next=items.ToArray();
                (next[index],next[to])=(next[to],next[index]);
                Commit(next,to);
            }
            Button(order,S("Mast.Lower"),()=>Move(index-1),id+"Lower").SetEnabled(index>0);
            Button(order,S("Mast.Raise"),()=>Move(index+1),id+"Raise").SetEnabled(index<items.Length-1);
        }
        fields(group,selected);
    }

    void MastEditor(VisualElement p,ShipGraphicStructure mast,double beam)
    {
        double Height()=>mast.mastSections is {Length:>0}?mast.mastSections.Sum(v=>v.height):mast.height;
        var hint=new Label();
        hint.AddToClassList("yard-caption");
        p.Add(hint);
        refresh.Add(()=>hint.text=S("Mast.Hint",Height().ToString("0.###"))+
            (mast.yards?.Any(v=>v.height>Height()+.00001)==true?" "+S("Mast.TooHigh"):""));
        MastList(p,"mastSections",mast.mastSections,a=>mast.mastSections=a,()=>{
            var previous=mast.mastSections?.LastOrDefault();
            var d=previous?.topDiameter??mast.width*beam;
            return new ShipMastSection{height=previous==null?mast.height:5,bottomDiameter=d,topDiameter=d};
        },v=>v with {},v=>$"{v.height:0.###} m  Ø {v.bottomDiameter:0.###} → {v.topDiameter:0.###} m",(group,v)=>{
            Number(group,S("Structure.Height"),()=>v.height,n=>v.height=Math.Max(.01,n),id:"mastSectionHeight");
            Number(group,S("Mast.Base"),()=>v.bottomDiameter,n=>v.bottomDiameter=Math.Max(.001,n),id:"mastBottom");
            Number(group,S("Mast.Top"),()=>v.topDiameter,n=>v.topDiameter=Math.Max(.001,n),id:"mastTop");
        });
        MastList(p,"yards",mast.yards,a=>mast.yards=a,()=>new ShipMastYard {
            height=Height()*.7,span=(mast.crossbarWidth>0?mast.crossbarWidth:.45)*beam,diameter=.14
        },v=>v with {},v=>$"{v.height:0.##} m  × {v.span:0.##} m  {v.angle:0.#}°",(group,v)=>{
            Number(group,S("Mast.YardHeight"),()=>v.height,n=>v.height=Math.Min(Height(),n),id:"yardHeight");
            Number(group,S("Structure.Crossbar"),()=>v.span,n=>v.span=Math.Max(.01,n),id:"yardSpan");
            Number(group,S("Mast.Diameter"),()=>v.diameter,n=>v.diameter=Math.Max(.001,n),id:"yardDiameter");
            Number(group,S("Mast.Tip"),()=>v.tipDiameter,n=>v.tipDiameter=n,id:"yardTip");
            Number(group,S("Mast.Angle"),()=>v.angle,n=>v.angle=n,signed:true,id:"yardAngle");
        });
        MastList(p,"rigging",mast.rigging,a=>mast.rigging=a,()=>new ShipRiggingLine {
            x1=beam*.28,z2=Height()*.8,diameter=.06
        },v=>v with {},v=>$"({v.x1:0.#}, {v.y1:0.#}, {v.z1:0.#}) → ({v.x2:0.#}, {v.y2:0.#}, {v.z2:0.#})",(group,v)=>{
            var note=new Label(S("Mast.Axes"));note.AddToClassList("yard-caption");group.Add(note);
            Section(group,S("Mast.From"));
            Number(group,"X (m)",()=>v.x1,n=>v.x1=n,signed:true,id:"lineX1");
            Number(group,"Y (m)",()=>v.y1,n=>v.y1=n,signed:true,id:"lineY1");
            Number(group,"Z (m)",()=>v.z1,n=>v.z1=n,signed:true,id:"lineZ1");
            Section(group,S("Mast.To"));
            Number(group,"X (m)",()=>v.x2,n=>v.x2=n,signed:true,id:"lineX2");
            Number(group,"Y (m)",()=>v.y2,n=>v.y2=n,signed:true,id:"lineY2");
            Number(group,"Z (m)",()=>v.z2,n=>v.z2=n,signed:true,id:"lineZ2");
            Number(group,S("Mast.Diameter"),()=>v.diameter,n=>v.diameter=Math.Max(.001,n),id:"lineDiameter");
            Number(group,S("Mast.Sag"),()=>v.sag,n=>v.sag=n,id:"lineSag");
        });
    }
}
}
