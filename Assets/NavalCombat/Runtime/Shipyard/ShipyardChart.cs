using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed class ShipyardChart : VisualElement
{
    public Func<List<(string Name,Color Color,List<Vector2> Points)>> Series;
    public bool Steps;
    public Rect PlotRect=>new(46,28,Mathf.Max(1,contentRect.width-70),Mathf.Max(1,contentRect.height-57));
    Vector2 Limits(Vector2[] points)=>new(Mathf.Max(1,points.Length==0?1:points.Max(p=>p.x)),Mathf.Max(1,points.Length==0?1:points.Max(p=>p.y)));
    static Vector2[] Points(List<(string Name,Color Color,List<Vector2> Points)> series)=>series.SelectMany(s=>s.Points).Where(p=>float.IsFinite(p.x)&&float.IsFinite(p.y)).ToArray();
    public Vector2 Project(Vector2 point,Vector2 limits)=>new(PlotRect.x+PlotRect.width*point.x/limits.x,PlotRect.yMax-PlotRect.height*point.y/limits.y);
    public ShipyardChart()
    {
        AddToClassList("yard-chart");generateVisualContent+=Draw;
        RegisterCallback<GeometryChangedEvent>(e=>{if(e.target==this)Refresh();});
    }
    public void Refresh()
    {
        Clear();var series=Series?.Invoke();if(series==null)return;
        var points=Points(series);var limits=Limits(points);var culture=CultureInfo.GetCultureInfo(NavalText.Instance.Culture);
        var ticks=points.Select(p=>p.x).Append(0).Distinct().OrderBy(x=>x).ToArray();
        if(ticks.Length>6)ticks=Enumerable.Range(0,5).Select(i=>limits.x*i/4).ToArray();
        foreach(var x in ticks)
        {
            var label=new Label(x.ToString("0.#",culture)){name="xTick",pickingMode=PickingMode.Ignore};label.AddToClassList("yard-chart-x-tick");
            label.style.left=Project(new(x,0),limits).x-28-resolvedStyle.borderLeftWidth;label.style.top=PlotRect.yMax+4;Add(label);
        }
        foreach(var y in new[]{0,limits.y/2,limits.y})
        {
            var label=new Label(y.ToString("0.#",culture)){pickingMode=PickingMode.Ignore};label.AddToClassList("yard-chart-y-tick");
            label.style.top=Project(new(0,y),limits).y-8;Add(label);
        }
        var legend=new VisualElement{pickingMode=PickingMode.Ignore};legend.AddToClassList("yard-chart-legend");Add(legend);
        foreach(var item in series){var label=new Label(item.Name){pickingMode=PickingMode.Ignore};label.style.color=item.Color;legend.Add(label);}
        MarkDirtyRepaint();
    }
    void Draw(MeshGenerationContext context)
    {
        var series=Series?.Invoke();if(series==null||contentRect.width<80)return;
        var points=Points(series);if(points.Length==0)return;var limits=Limits(points);var plot=PlotRect;
        var painter=context.painter2D;painter.lineWidth=1;painter.strokeColor=new Color(.25f,.37f,.43f);
        foreach(var y in new[]{0,limits.y/2,limits.y})
        {painter.BeginPath();painter.MoveTo(Project(new(0,y),limits));painter.LineTo(Project(new(limits.x,y),limits));painter.Stroke();}
        painter.BeginPath();painter.MoveTo(plot.position);painter.LineTo(new(plot.x,plot.yMax));painter.Stroke();
        foreach(var tick in this.Query<Label>("xTick").ToList())
        {
            float x=tick.resolvedStyle.left+28;painter.BeginPath();painter.MoveTo(new(x,plot.yMax));painter.LineTo(new(x,plot.yMax+4));painter.Stroke();
        }
        foreach(var item in series)
        {
            painter.strokeColor=item.Color;painter.lineWidth=2;painter.BeginPath();bool first=true;Vector2 previous=default;
            var values=item.Points.Where(p=>float.IsFinite(p.x)&&float.IsFinite(p.y)).OrderBy(p=>p.x).ToArray();
            foreach(var point in values)
            {
                var next=Project(point,limits);
                if(first){painter.MoveTo(next);first=false;}else{if(Steps)painter.LineTo(new(next.x,previous.y));painter.LineTo(next);}previous=next;
            }
            painter.Stroke();painter.fillColor=item.Color;
            foreach(var point in values){painter.BeginPath();painter.Arc(Project(point,limits),2.5f,0,360);painter.Fill();}
        }
    }
}
}
