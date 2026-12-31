using NavalCombat.Avalonia.Resources;
using NavalCombat.Avalonia.ViewModels;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public abstract class NavalDiagram : VisualElement
{
    protected Color Theme(string name)=>panel.visualTree.customStyle.TryGetValue(new CustomStyleProperty<Color>(name),out var color)?color:resolvedStyle.color;
    protected static Vector2 Direction(double angle)=>new((float)Math.Sin(angle*Math.PI/180),-(float)Math.Cos(angle*Math.PI/180));
    protected static void Line(Painter2D p,Vector2 a,Vector2 b,Color color,float width=1)
    {p.strokeColor=color;p.lineWidth=width;p.BeginPath();p.MoveTo(a);p.LineTo(b);p.Stroke();}
    protected static void Arrow(Painter2D p,Vector2 a,Vector2 b,Color color)
    {Line(p,a,b,color,2);var d=(b-a).normalized;var n=new Vector2(-d.y,d.x);Line(p,b,b-d*9+n*4,color,2);Line(p,b,b-d*9-n*4,color,2);}
    protected static void Dot(Painter2D p,Vector2 at,Color color,float radius=4)
    {p.fillColor=color;p.BeginPath();p.Arc(at,radius,0,360);p.Fill();}
    protected static void Wedge(Painter2D p,Vector2 at,float radius,double start,double coverage,Color color)
    {p.fillColor=color;p.BeginPath();p.MoveTo(at);int n=Math.Max(2,(int)Math.Ceiling(coverage/5));for(int i=0;i<=n;i++)p.LineTo(at+Direction(start+coverage*i/n)*radius);p.ClosePath();p.Fill();}
}
public sealed class NavalTorpedoDiagram : NavalDiagram
{
    enum Track { Bearing, Torpedo, Target, Friendly }
    readonly VisualElement plot=new();
    readonly Label shooter,enemy,intercept,distance,travel,friendly;
    readonly VisualElement friendlyKey;
    Vector2 friendlyStart,friendlyEnd,risk;
    Vector2 a,b,hit;
    TorpedoTargetSnapshot target;TorpedoMountOption option;double heading;float zoom=1;Vector2 pan;bool dragging;
    public NavalTorpedoDiagram()
    {
        AddToClassList("torpedo-diagram");style.visibility=Visibility.Hidden;
        plot.AddToClassList("torpedo-plot");Add(plot);
        plot.generateVisualContent+=Draw;
        plot.RegisterCallback<GeometryChangedEvent>(_=>UpdatePlot());
        Label Caption(string text,string style)
        {
            var label=new Label(text){pickingMode=PickingMode.Ignore};
            label.AddToClassList("torpedo-caption");label.AddToClassList(style);plot.Add(label);
            return label;
        }
        Caption("N ↑","north");
        shooter=Caption(T("Shooter"),"shooter");
        enemy=Caption("","target");
        intercept=Caption(T("Intercept"),"intercept");
        distance=Caption("","bearing");
        travel=Caption("","travel");
        friendly=Caption("","lane-blocker");

        var legend=new VisualElement();legend.AddToClassList("torpedo-legend");Add(legend);
        VisualElement Key(Track track,string text)
        {
            var item=new VisualElement();item.AddToClassList("torpedo-key");legend.Add(item);
            var sample=new VisualElement();sample.AddToClassList("torpedo-sample");item.Add(sample);
            sample.generateVisualContent+=c=>DrawTrack(c.painter2D,track,new(0,5),new(sample.contentRect.width,5));
            item.Add(new Label(text));
            return item;
        }
        Key(Track.Bearing,T("SightLine"));
        Key(Track.Torpedo,T("TorpedoLine"));
        Key(Track.Target,T("TargetLine"));
        friendlyKey=Key(Track.Friendly,T("FriendlyLine"));
        RegisterCallback<WheelEvent>(e=>{Zoom(e.delta.y<0?1.15f:1/1.15f);e.StopPropagation();});
        RegisterCallback<PointerDownEvent>(e=>{if(e.button==0){dragging=true;this.CapturePointer(e.pointerId);e.StopPropagation();}});
        RegisterCallback<PointerMoveEvent>(e=>{if(dragging){pan+=new Vector2(e.deltaPosition.x,e.deltaPosition.y);UpdatePlot();}});
        RegisterCallback<PointerUpEvent>(e=>{dragging=false;this.ReleasePointer(e.pointerId);});
        RegisterCallback<PointerCaptureOutEvent>(_=>dragging=false);
    }
    static string T(string key,params object[] args)=>NavalCombatStrings.Text("Ui.TorpedoAnalysis."+key,args);
    public void SetSelection(double heading,TorpedoTargetSnapshot target,TorpedoMountOption option,string blockingShipName)
    {
        this.heading=heading;this.target=target;this.option=option;style.visibility=Visibility.Visible;
        var e=option.Evaluation;
        enemy.text=target.Name;
        friendly.text=blockingShipName;
        friendly.style.display=friendlyKey.style.display=e.Conflict!=null?DisplayStyle.Flex:DisplayStyle.None;
        distance.text=T("PlotDistance",e.CurrentDistanceYards);
        travel.text=e.HasSolution?T("PlotTravel",e.InterceptionYards,e.ArrivalSeconds):"";
        travel.style.display=intercept.style.display=e.HasSolution?DisplayStyle.Flex:DisplayStyle.None;
        ResetView();
    }
    public void Zoom(float value){zoom=Mathf.Clamp(zoom*value,.25f,8);UpdatePlot();}
    public void ResetView(){zoom=1;pan=Vector2.zero;UpdatePlot();}
    void UpdatePlot()
    {
        var rect=plot.contentRect;
        if(option==null||!(rect.width>0 && rect.height>0))return;
        var e=option.Evaluation;
        var current=new Vector2((float)target.X,-(float)target.Y);
        var aim=Direction(e.Azimuth)*(float)e.InterceptionYards;
        var min=Vector2.Min(Vector2.zero,current);var max=Vector2.Max(Vector2.zero,current);
        if(e.HasSolution){min=Vector2.Min(min,aim);max=Vector2.Max(max,aim);}
        Vector2 start=default,end=default;
        if(e.Conflict is { } conflict)
        {
            start=new Vector2((float)conflict.StartEastYards,-(float)conflict.StartNorthYards);
            end=new Vector2((float)conflict.PredictedEastYards,-(float)conflict.PredictedNorthYards);
            min=Vector2.Min(min,Vector2.Min(start,end));
            max=Vector2.Max(max,Vector2.Max(start,end));
        }
        var center=(min+max)/2;
        float scale=Mathf.Min(Mathf.Max(1,rect.width-160)/Mathf.Max(200,max.x-min.x),
            Mathf.Max(1,rect.height-104)/Mathf.Max(200,max.y-min.y))*zoom;
        Vector2 Project(Vector2 v)=>rect.center+(v-center)*scale+pan;
        a=Project(Vector2.zero);b=Project(current);hit=e.HasSolution?Project(aim):b;
        static void Place(Label label,Vector2 at)
        {
            label.style.left=at.x;label.style.top=at.y;
        }
        Place(shooter,a+new Vector2(0,Direction(heading).y<0?22:-22));
        float side=e.HasSolution && hit.y<b.y ? 1 : -1;
        Place(enemy,b+new Vector2(0,side*24));
        Place(intercept,hit-new Vector2(0,side*24));
        if(e.Conflict is { } danger)
        {
            friendlyStart=Project(start);
            friendlyEnd=Project(end);
            risk=Project(Direction(e.Azimuth)*(float)danger.DistanceYards);
            // Keep the ship name on the start side of the crossing.
            float offset=friendlyStart.y<risk.y?-22:22;
            Place(friendly,friendlyStart+new Vector2(0,offset));
        }
        // Keep both measurements outside the firing triangle, including on near-vertical tracks.
        void TrackLabel(Label label,Vector2 end,float outward)
        {
            var normal=Vector2.Perpendicular(end-a).normalized*outward;
            var size=label.MeasureTextSize(label.text,0,MeasureMode.Undefined,0,MeasureMode.Undefined);
            float offset=(Mathf.Abs(normal.x)*size.x+Mathf.Abs(normal.y)*size.y)/2+9;
            var position=(a+end)/2+normal*offset;
            if(e.Conflict!=null)
            {
                // The opaque range labels can cover a whole crossing track on a short shot.
                // Shift along the line first. The same readings remain in the details if space runs out.
                var min=Vector2.Min(friendlyStart,Vector2.Min(friendlyEnd,risk));
                var max=Vector2.Max(friendlyStart,Vector2.Max(friendlyEnd,risk));
                var lane=Rect.MinMaxRect(min.x-9,min.y-9,max.x+9,max.y+9);
                bool CoversLane(Vector2 at)=>lane.Overlaps(new Rect(at-size/2,size));
                if(CoversLane(position))position-=.2f*(end-a);
                if(CoversLane(position))position+=.4f*(end-a);
                label.style.visibility=CoversLane(position)?Visibility.Hidden:StyleKeyword.Null;
            }
            else label.style.visibility=StyleKeyword.Null;
            Place(label,position);
        }
        float turn=Vector2.Dot(Vector2.Perpendicular(b-a),hit-a)<0 ? -1 : 1;
        TrackLabel(distance,b,-turn);
        if(e.HasSolution)TrackLabel(travel,hit,turn);
        plot.MarkDirtyRepaint();
    }
    void DrawTrack(Painter2D p,Track track,Vector2 start,Vector2 end)
    {
        if(track==Track.Torpedo){Line(p,start,end,Theme("--ui-link"),2);return;}
        bool bearing=track==Track.Bearing;
        bool ally=track==Track.Friendly;
        p.SetDashPattern(bearing?8:ally?6:2,bearing?5:4);
        Line(p,start,end,Theme(bearing?"--ui-muted":ally?"--ui-danger":"--ui-warning"),bearing?1.5f:2);
        p.SetDashPattern(ReadOnlySpan<float>.Empty);
    }
    void Draw(MeshGenerationContext c)
    {
        if(option==null||plot.contentRect.width<1||plot.contentRect.height<1)return;
        var p=c.painter2D;
        var blue=Theme("--ui-link");var orange=Theme("--ui-warning");var green=Theme("--ui-accent-hover");
        var sector=blue;sector.a=.15f;
        foreach(var arc in option.Arcs)Wedge(p,a,60,heading+arc.Start,arc.Coverage,sector);
        DrawTrack(p,Track.Bearing,a,b);
        if(option.Evaluation.HasSolution)
        {
            DrawTrack(p,Track.Target,b,hit);
            DrawTrack(p,Track.Torpedo,a,hit);
            if((hit-a).magnitude>48)
            {
                var tip=Vector2.Lerp(a,hit,.72f);
                Arrow(p,tip-(hit-a).normalized*10,tip,blue);
            }
            Line(p,hit-Vector2.one*5,hit+Vector2.one*5,blue,2);
            Line(p,hit+new Vector2(-5,5),hit+new Vector2(5,-5),blue,2);
        }
        if(option.Evaluation.Conflict!=null)
        {
            var danger=Theme("--ui-danger");
            DrawTrack(p,Track.Friendly,friendlyStart,friendlyEnd);
            Dot(p,friendlyStart,danger,4);
            if((friendlyEnd-friendlyStart).magnitude>30)
            {
                var direction=(friendlyEnd-friendlyStart).normalized;
                var tip=friendlyEnd-direction*12;
                Arrow(p,tip-direction*10,tip,danger);
            }
            Line(p,risk-Vector2.one*6,risk+Vector2.one*6,danger,3);
            Line(p,risk+new Vector2(-6,6),risk+new Vector2(6,-6),danger,3);
        }
        Dot(p,a,green,5);Dot(p,b,orange,5);
        Arrow(p,a,a+Direction(heading)*25,green);
        Arrow(p,b,b+Direction(target.Heading)*25,orange);
    }
}
public sealed class NavalHistoryChart : VisualElement
{
    static readonly Color32[] palette={new(51,102,153,255),new(191,87,0,255),new(46,125,50,255),new(123,31,162,255),new(194,24,91,255),new(0,121,107,255),new(97,97,97,255),new(255,179,0,255)};
    public NavalHistoryChart(HistoryChartSnapshot value)
    {
        AddToClassList("history-card");
        bool fire=value.Bars.Count>0&&value.Bars[0].Segments.Count==2;
        Color32[] barColors=fire?new Color32[]{new(50,118,64,255),new(112,112,112,255)}:new Color32[]{new(154,68,30,255),new(142,112,28,255),new(63,88,118,255)};
        var legend=new VisualElement();legend.AddToClassList("history-legend");
        VisualElement barColumn=null;
        HistoryStackedBarChart barChart=null;
        void Entry(Color color,string text)
        {
            var row=new VisualElement();row.AddToClassList("history-legend-row");
            var swatch=new VisualElement();swatch.AddToClassList("history-swatch");swatch.style.backgroundColor=color;row.Add(swatch);
            var label=new Label(text);label.style.whiteSpace=WhiteSpace.Normal;label.style.flexShrink=1;row.Add(label);legend.Add(row);
        }
        if(!value.IsBarChart)
        {
            var chart=new HistoryPieChart();chart.style.flexGrow=0;chart.AddToClassList("history-pie");
            chart.SetSlices(value.Slices.Select((v,i)=>new HistoryPieSlice{label=v.Label,value=(float)v.Value,color=palette[i%palette.Length]}));Add(chart);
            double total=value.Slices.Sum(v=>v.Value);
            if(total<=0)legend.Add(new Label(value.EmptyMessage));
            for(int i=0;i<value.Slices.Count;i++)
            {
                var v=value.Slices[i];string text=$"{v.Label}: {v.Value:0.##} ({v.Value/total:P1})";
                if(value.Detailed)
                {
                    double avg=v.Count>0?v.Value/v.Count:0;
                    text=NavalText.Instance.Get("{0}: {1} DP ({2}), {3} hits, avg {4} DP",v.Label,v.Value.ToString("0.##"),(v.Value/total).ToString("P1"),v.Count,avg.ToString("0.##"));
                    if(v.Samples?.Count>=2)
                    {
                        double std=Math.Sqrt(v.Samples.Sum(x=>(x-avg)*(x-avg))/v.Samples.Count);
                        text=NavalText.Instance.Get("{0}: {1} DP ({2}), {3} hits, avg {4} DP, std dev {5} DP",v.Label,v.Value.ToString("0.##"),(v.Value/total).ToString("P1"),v.Count,avg.ToString("0.##"),std.ToString("0.##"));
                    }
                }
                Entry(palette[i%palette.Length],text);
            }
        }
        else
        {
            legend.AddToClassList("history-bar-legend");
            var colors=barColors;
            var chart=new HistoryStackedBarChart();chart.AddToClassList("history-bars");
            chart.SetBars(value.Bars.Select(b=>new HistoryBarItem{label=b.Label,segments=b.Segments.Select((v,i)=>new HistoryBarSegment{label=v.Label,count=(int)v.Value,color=colors[i%colors.Length]}).ToList()}));
            barChart=chart;
            barColumn=new VisualElement();barColumn.AddToClassList("history-bar-column");
            barColumn.Add(chart);Add(barColumn);
            double total=value.Bars.Sum(b=>b.Segments.Sum(v=>v.Value));
            if(total<=0)legend.Add(new Label(value.EmptyMessage));
            else for(int i=0;i<value.Bars[0].Segments.Count;i++)
            {
                double count=value.Bars.Sum(b=>b.Segments[i].Value);
                Entry(colors[i%colors.Length],$"{value.Bars[0].Segments[i].Label}: {count:0} ({count/total:P1})");
            }
        }
        Add(legend);
        if(value.IsBarChart)
        {
            var colors=barColors;
            var details=new VisualElement();details.AddToClassList("history-bar-details");
            foreach(var bar in value.Bars)
            {
                var column=new VisualElement();column.AddToClassList("history-bar-detail");
                var title=new Label(bar.Label);title.AddToClassList("history-bar-detail-title");column.Add(title);
                double total=bar.Segments.Sum(s=>s.Value);
                for(int i=0;i<bar.Segments.Count;i++)
                {
                    var segment=bar.Segments[i];
                    var text=$"{segment.Label}: {segment.Value:0} ({(total>0?segment.Value/total:0):P0})";
                    var row=new VisualElement();row.AddToClassList("history-legend-row");
                    var swatch=new VisualElement();swatch.AddToClassList("history-swatch");swatch.style.backgroundColor=(Color)colors[i%colors.Length];row.Add(swatch);
                    var label=new Label(text){tooltip=text};label.style.whiteSpace=WhiteSpace.Normal;label.style.flexShrink=1;row.Add(label);
                    column.Add(row);
                }
                details.Add(column);
                column.RegisterCallback<GeometryChangedEvent>(_=>
                    details.style.height=details.Children().Max(c=>c.layout.height)+8f);
            }
            barColumn.Add(details);
            void AlignDetails()
            {
                var rects=barChart.GetColumnRects();
                for(int i=0;i<details.childCount&&i<rects.Count;i++)
                {
                    var column=details[i];
                    column.style.width=rects[i].width;
                    column.style.left=rects[i].x;
                }
            }
            barChart.RegisterCallback<GeometryChangedEvent>(_=>AlignDetails());
            AlignDetails();
        }
    }
}
public sealed class NavalWeaponDiagram : VisualElement
{
    public NavalWeaponDiagram(WeaponDiagramSnapshot value)
    {
        AddToClassList("weapon-diagram");
        Add(new WeaponPlot(value,false));
        if(value.PenetrationPoints.Count>0)Add(new WeaponPlot(value,true));
    }

    sealed class WeaponPlot : NavalDiagram
    {
        readonly WeaponDiagramSnapshot snapshot;
        readonly bool penetration;
        readonly List<(string Text,Vector2 Position,float Size,Color Color,bool Backdrop)> captions=new();
        readonly List<Label> captionLabels=new();
        bool captionsPending;
        public WeaponPlot(WeaponDiagramSnapshot value,bool penetration)
        {
            snapshot=value;this.penetration=penetration;
            AddToClassList(penetration?"weapon-penetration":"weapon-sectors");
            generateVisualContent+=Draw;
        }
        void TextAt(MeshGenerationContext c,string text,Vector2 at,float size=12,Color? color=null,bool backdrop=false)
            =>captions.Add((text,at,size,color??resolvedStyle.color,backdrop));
        void UpdateCaptions()
        {
            captionsPending=false;
            for(int i=0;i<captions.Count;i++)
            {
                if(i==captionLabels.Count)
                {
                    var label=new Label{pickingMode=PickingMode.Ignore};
                    label.AddToClassList("weapon-plot-caption");Add(label);captionLabels.Add(label);
                }
                var caption=captions[i];var element=captionLabels[i];
                element.EnableInClassList("belt-label",caption.Backdrop);
                element.text=caption.Text;element.style.left=caption.Position.x;element.style.top=caption.Position.y;
                element.style.fontSize=caption.Size;element.style.color=caption.Color;element.style.display=DisplayStyle.Flex;
            }
            for(int i=captions.Count;i<captionLabels.Count;i++)captionLabels[i].style.display=DisplayStyle.None;
        }
        static string T(string key,params object[] args)=>NavalCombatStrings.Text("Ui.Shell."+key,args);
        static void Dashed(Painter2D p,Vector2 a,Vector2 b,Color color,float dash=5,float width=1)
        {
            float length=Vector2.Distance(a,b);if(length<=0)return;
            var direction=(b-a)/length;
            for(float offset=0;offset<length;offset+=dash*1.6f)
                Line(p,a+direction*offset,a+direction*Mathf.Min(length,offset+dash),color,width);
        }
        void Draw(MeshGenerationContext c)
        {
            captions.Clear();
            if(contentRect.width<100||contentRect.height<100)return;
            if(penetration)DrawPenetration(c);else DrawSectors(c);
            if(!captionsPending){captionsPending=true;schedule.Execute(UpdateCaptions);}
        }
        void DrawSectors(MeshGenerationContext c)
        {
            var p=c.painter2D;
            var grid=Theme("--ui-border");
            var sectorColor=Theme("--ui-link");
            var fill=sectorColor;fill.a=.35f;
            TextAt(c,snapshot.Caption,new(10,7),13);
            float cw=(contentRect.width-12)/3,ch=(contentRect.height-32)/3;
            foreach(var sector in snapshot.MountSectors)
            {
                var (row,column)=GridPosition(sector.Location);
                var rect=new Rect(6+column*cw+4,28+row*ch+4,cw-8,ch-8);
                Line(p,rect.min,new(rect.xMax,rect.yMin),grid);Line(p,new(rect.xMax,rect.yMin),rect.max,grid);
                Line(p,rect.max,new(rect.xMin,rect.yMax),grid);Line(p,new(rect.xMin,rect.yMax),rect.min,grid);
                var outline=sector.Barrels>0?Theme("--ui-secondary"):Theme("--ui-border-strong");
                float radius=Mathf.Max(8,Mathf.Min(rect.width,rect.height-18)*.33f);
                var center=new Vector2(rect.center.x,rect.y+radius+9);
                foreach(var arc in sector.Arcs)
                {
                    if(arc.CoverageDeg<=0)continue;
                    Wedge(p,center,radius,arc.StartDeg,arc.CoverageDeg,fill);
                    var first=center+Direction(arc.StartDeg)*radius;
                    var last=center+Direction(arc.StartDeg+arc.CoverageDeg)*radius;
                    if(arc.IsCrossDeckFire){Dashed(p,center,first,sectorColor,2);Dashed(p,center,last,sectorColor,2);}
                    else{Line(p,center,first,sectorColor);Line(p,center,last,sectorColor);}
                }
                p.strokeColor=outline;p.lineWidth=1;p.BeginPath();p.Arc(center,radius,0,360);p.Stroke();
                Line(p,center,center+Vector2.down*(radius+4),outline);
                if(sector.Barrels>0)TextAt(c,$"{sector.Mounts}× / {sector.Barrels} {snapshot.MountUnitLabel}",new(rect.x+3,rect.yMax-17),12);
            }
        }
        void DrawPenetration(MeshGenerationContext c)
        {
            var p=c.painter2D;var points=snapshot.PenetrationPoints;
            var grid=Theme("--ui-border");
            var axis=Theme("--ui-secondary");
            var vertical=Theme("--ui-accent-hover");
            var horizontal=Theme("--ui-link");
            var belt=Theme("--ui-warning");
            TextAt(c,T("PenetrationByRange"),new(42,7),13);
            var bounds=new Rect(42,70,contentRect.width-64,contentRect.height-112);
            double maxX=Math.Max(1,Math.Max(snapshot.MaximumRangeYards,points.Max(v=>v.DistanceYards)));
            double rawMax=Math.Max(1,Math.Max(snapshot.MainBeltEffectiveInches,points.Max(v=>Math.Max(v.VerticalInches,v.HorizontalInches))))*1.1;
            double magnitude=Math.Pow(10,Math.Floor(Math.Log10(rawMax))),normalized=rawMax/magnitude;
            double maxY=(normalized<=1?1:normalized<=2?2:normalized<=5?5:10)*magnitude;
            Vector2 Plot(double x,double y)=>new(bounds.x+(float)(x/maxX)*bounds.width,bounds.yMax-(float)(y/maxY)*bounds.height);
            for(int i=0;i<=5;i++)
            {
                float fraction=i/5f,x=bounds.x+bounds.width*fraction,y=bounds.yMax-bounds.height*fraction;
                if(i>0){Line(p,new(x,bounds.y),new(x,bounds.yMax),grid);Line(p,new(bounds.x,y),new(bounds.xMax,y),grid);}
                Line(p,new(x,bounds.yMax),new(x,bounds.yMax+4),axis);
                Line(p,new(bounds.x-4,y),new(bounds.x,y),axis);
                double distance=maxX*fraction;
                TextAt(c,distance>=1000?$"{distance/1000:0.#}k":$"{distance:0}",new(x-9,bounds.yMax+7),12,axis);
                if(i>0)TextAt(c,$"{maxY*fraction:0.#}",new(8,y-7),12,axis);
            }
            Line(p,new(bounds.x,bounds.y),new(bounds.x,bounds.yMax),axis);
            Line(p,new(bounds.x,bounds.yMax),bounds.max,axis);
            for(int i=1;i<points.Count;i++)
            {
                var a=points[i-1];var b=points[i];
                Line(p,Plot(a.DistanceYards,a.VerticalInches),Plot(b.DistanceYards,b.VerticalInches),vertical,2);
                Dashed(p,Plot(a.DistanceYards,a.HorizontalInches),Plot(b.DistanceYards,b.HorizontalInches),horizontal,6,1.5f);
            }
            if(snapshot.MainBeltEffectiveInches>0)
            {
                var a=Plot(0,snapshot.MainBeltEffectiveInches);var b=Plot(maxX,snapshot.MainBeltEffectiveInches);
                Dashed(p,a,b,belt,2);
                TextAt(c,T("MainBeltEffValueIn",snapshot.MainBeltEffectiveInches),a+new Vector2(4,-18),12,belt,true);
            }
            TextAt(c,T("PenetrationIn"),new(bounds.x,24),12,axis);
            Line(p,new(bounds.x,51),new(bounds.x+24,51),vertical,2);
            TextAt(c,T("VerticalPenetration"),new(bounds.x+30,43),12,vertical);
            float legendX=bounds.x+bounds.width*.52f;
            Dashed(p,new(legendX,51),new(legendX+24,51),horizontal,6,1.5f);
            TextAt(c,T("HorizontalPenetration"),new(legendX+30,43),12,horizontal);
            TextAt(c,T("DistanceYd"),new(bounds.center.x-35,bounds.yMax+22),12,axis);
        }
        static (int Row,int Column) GridPosition(NavalCombatCore.MountLocation location)=>location switch
        {
            NavalCombatCore.MountLocation.PortForward=>(0,0),
            NavalCombatCore.MountLocation.Forward=>(0,1),
            NavalCombatCore.MountLocation.StarboardForward=>(0,2),
            NavalCombatCore.MountLocation.PortMidship=>(1,0),
            NavalCombatCore.MountLocation.Midship=>(1,1),
            NavalCombatCore.MountLocation.StarboardMidship=>(1,2),
            NavalCombatCore.MountLocation.PortAfter=>(2,0),
            NavalCombatCore.MountLocation.After=>(2,1),
            NavalCombatCore.MountLocation.StarboardAfter=>(2,2),
            _=>(1,1)
        };
    }
}
}
