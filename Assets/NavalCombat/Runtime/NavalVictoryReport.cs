using CoreUtils;
using NavalCombat.Avalonia.Services;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    // A report can stay underneath a ship dossier. Keep its plans until the report itself closes.
    sealed class VictoryPlans : IDisposable
    {
        readonly Dictionary<ShipClass,Texture2D> cache=new();
        readonly HashSet<ShipClass> classes=new();
        readonly Dictionary<ShipClass,(ShipClassPlaceholderRenderInput input,ShipClassGraphicLayout layout)> layouts=new();
        ShipClassPlaceholderImageRenderSettings settings=ShipDetailRenderer.DefaultSettings();
        bool disposed;

        public VictoryPlans()
        {
            settings.canvasWidth=960;
            settings.canvasHeight=200;
            settings.hullPadding=10;
            settings.pixelsPerMeter=double.PositiveInfinity;
        }

        // Measure both sides together when the detail tab first becomes visible.
        void Measure()
        {
            foreach(var shipClass in classes)
            {
                var input=ShipDetailRenderer.ClassInput(shipClass);
                var layout=ShipGraphicLayoutBuilder.Build(input);
                layouts.Add(shipClass,(input,layout));
                settings.pixelsPerMeter=Math.Min(settings.pixelsPerMeter,
                    ShipClassPlaceholderImageRendererCore.FittedPixelsPerMeter(input,layout,settings));
            }
            classes.Clear();
        }

        public void Populate(ScrollView list,List<(VisualElement row,ShipClass shipClass,Image image)> plans)
        {
            foreach(var plan in plans)classes.Add(plan.shipClass);
            void UpdateVisible(float offset)
            {
                float height=list.contentViewport.layout.height;
                if(disposed || !(height>0))return;
                if(classes.Count>0)Measure();
                foreach(var (row,shipClass,image) in plans)
                {
                    if(image.image!=null)continue;
                    var bounds=row.layout;
                    if(bounds.yMax<offset || bounds.yMin>offset+height)continue;
                    if(!cache.TryGetValue(shipClass,out var plan))
                    {
                        var (input,layout)=layouts[shipClass];
                        cache[shipClass]=plan=ShipDetailRenderer.RenderClassBitmap(input,settings,layout);
                        layouts.Remove(shipClass);
                    }
                    image.image=plan;
                }
            }
            list.contentViewport.RegisterCallback<GeometryChangedEvent>(_=>UpdateVisible(list.scrollOffset.y));
            list.contentContainer.RegisterCallback<GeometryChangedEvent>(_=>UpdateVisible(list.scrollOffset.y));
            list.verticalScroller.valueChanged+=UpdateVisible;
        }

        public void Dispose()
        {
            disposed=true;
            foreach(var plan in cache.Values)Destroy(plan);
            cache.Clear();
            layouts.Clear();
            classes.Clear();
        }
    }

    VisualElement BuildVictoryReport(VictoryPlans plans)
    {
        var status=Session.Victory ?? VictoryStatus.Generate(Session.GameState);var body=new VisualElement{name="victoryReport"};
        body.AddToClassList("grow");var tabs=new TabView();body.Add(tabs);
        var summary=new Tab(Message("Summary","概要","汇总","彙總"));var detail=new Tab(Message("Detail","詳細","逐舰详情","逐艦詳情"));tabs.Add(summary);tabs.Add(detail);
        var summaryScroll=new ScrollView();summaryScroll.AddToClassList("grow");summary.Add(summaryScroll);
        var legend = new VisualElement();
        legend.AddToClassList("victory-legend");
        detail.Add(legend);
        void Key(string css,string caption)
        {
            var item=new VisualElement();
            item.AddToClassList("victory-key");
            var swatch=new VisualElement();
            swatch.AddToClassList("victory-swatch");
            swatch.AddToClassList(css);
            item.Add(swatch);
            item.Add(new Label(caption));
            legend.Add(item);
        }
        Key("victory-remaining",Message("Remaining","残存","剩余","剩餘"));
        Key("victory-lost",Message("Damage in this battle","今回の損害","本场新增损伤","本場新增損傷"));
        Key("victory-initial",Message("Initial damage","初期損害","初始损伤","初始損傷"));
        var columns = new VisualElement();
        columns.AddToClassList("columns");
        detail.Add(columns);
        bool restricted=Session.HasPlayerFog && Session.Phase!=NavalCombat.Application.BattlePhase.Ended;
        foreach(var side in status.sideVictoryStatuses)
        {
            if(restricted && side.sideObjectId!=Session.PlayerRootGroupId)continue;
            var card=new VisualElement();card.AddToClassList("victory-card");summaryScroll.Add(card);
            card.Add(Text(restricted?side.name:side.name+" · "+NavalText.Instance.GetEnum(side.victoryLevel),"title"));
            if(!restricted)card.Add(Text($"{Message("Committed VP","投入戦力","投入胜利点","投入勝利點")}: {side.initialCommitVictoryPoint:0.0}   VP: {side.victoryPoint:0.0}   {Message("Loss VP","損失戦力","损失胜利点","損失勝利點")}: {side.lossVictoryPoint:0.0}\n{Message("Self loss ratio","自軍損失率","己方损失率","己方損失率")}: {side.selfLossRatio:P1}   {Message("Enemy/self loss ratio","敵味方損失比","敌我损失比","敵我損失比")}: {side.otherOverSelfLossRatio:0.00}"));
            foreach (var loss in Session.ImmobileShipLosses.Where(loss =>
                ((IShipGroupMember)loss.ship).GetRootParent()?.objectId == side.sideObjectId))
                card.Add(Text(string.Format(Message(
                    "{0} ruled sunk · nearest armed enemy {1}, {2:N0} yd · no armed mobile support",
                    "{0} 沈没判定 · 最寄りの武装敵艦 {1}、{2:N0} ヤード · 航行可能な武装友艦なし",
                    "{0} 判沉 · 最近武装敌舰 {1}，相距 {2:N0} 码 · 附近无可机动武装友舰",
                    "{0} 判沉 · 最近武裝敵艦 {1}，相距 {2:N0} 碼 · 附近無可機動武裝友艦"),
                    loss.ship.GetMemberName(), loss.enemy.GetMemberName(), loss.yards)));
            var rows=side.shipTypeLossItems.Select(s=>new[]{NavalText.Instance.GetEnum(s.shipType),s.undamaged.ToString(),s.light.ToString(),s.medium.ToString(),s.heavy.ToString(),s.sunk.ToString(),s.lossVictoryPoint.ToString("0.0")}).ToList();
            var table=new MultiColumnListView();table.style.height=40+28*Mathf.Min(10,rows.Count);
            ConfigureTable(table,rows,new[]{Message("Type","艦種","舰种","艦種"),Message("None","無傷","完好","完好"),Message("Light","軽微","轻伤","輕傷"),Message("Medium","中破","中伤","中傷"),Message("Heavy","大破","重伤","重傷"),Message("Sunk","沈没","沉没","沉沒"),"Loss VP"},new[]{170f,75f,75f,75f,75f,75f,100f});card.Add(table);
            var column = VictoryDetailColumn(side, restricted, plans);
            if (side.sideObjectId == Session.PlayerRootGroupId) columns.Insert(0, column);
            else columns.Add(column);
        }
        if (columns.childCount > 1) columns[0].AddToClassList("victory-divider");
        return body;
    }

    void VictoryMetric(VisualElement parent,string icon,string caption,string value)
    {
        var metric=new VisualElement{tooltip=caption,focusable=true};
        metric.AddToClassList("victory-metric");
        metric.AddToClassList("metric-"+icon);
        var glyph=new Image{vectorImage=Resources.Load<VectorImage>("Naval/HudIcons/stat-"+icon),pickingMode=PickingMode.Ignore};
        metric.Add(glyph);
        metric.Add(new Label(value){pickingMode=PickingMode.Ignore});
        tooltips.AttachTooltip(metric,above:true);
        parent.Add(metric);
    }

    VisualElement VictoryDetailColumn(SideVictoryStatus side, bool restricted, VictoryPlans plans)
    {
        var column = new VisualElement();
        column.AddToClassList("victory-side");
        var header = new VisualElement();
        header.AddToClassList("victory-heading");
        column.Add(header);
        header.Add(Text(side.name, "title"));
        string sunk = Message("Sunk","沈没","沉没","沉沒");
        header.Add(Text($"{sunk}  {side.shipDetailItems.Count(s => s.isSunk)} / {side.shipDetailItems.Count}", "victory-count"));

        // Reserve equal space for both sides, even when only one side needs to scroll.
        var list = new ScrollView{verticalScrollerVisibility=ScrollerVisibility.AlwaysVisible};
        list.AddToClassList("grow");
        column.Add(list);
        var images=new List<(VisualElement,ShipClass,Image)>();
        foreach (var ship in side.shipDetailItems)
        {
            var row = new VisualElement();
            row.AddToClassList("victory-ship");
            list.Add(row);
            var label = ship.isSunk ? $"{ship.name} <color=#ff837a>· {sunk}</color>" : ship.name;
            var log = EntityManager.Instance.Get<ShipLog>(ship.shipObjectId);
            var heading=new VisualElement();
            heading.AddToClassList("victory-ship-heading");
            row.Add(heading);
            if(log?.shipClass!=null && !log.IsLandBattery())
            {
                var plan=new Image{scaleMode=ScaleMode.ScaleToFit,pickingMode=PickingMode.Ignore};
                plan.AddToClassList("victory-plan");
                heading.Add(plan);
                images.Add((row,log.shipClass,plan));
            }
            TextElement title;
            if (log != null && Session.CanInspect(log))
            {
                var link = ActionButton(heading, label, () => OpenShipState(log));
                link.name = "reportShipState-" + ship.shipObjectId;
                link.tooltip = U("Ui.Ship State");
                link.AddToClassList("dossier-inline-link");
                title = link;
            }
            else
            {
                title = new Label(label);
                heading.Add(title);
            }
            title.AddToClassList("section-title");
            title.enableRichText=true;
            var bar = new VisualElement{focusable=true};
            bar.AddToClassList("victory-damage");
            var damage=Message("Damage","損害","损伤","損傷");
            bar.tooltip=$"{damage}  {ship.initialDamageRatio:P1} → {ship.currentDamageRatio:P1}";
            tooltips.AttachTooltip(bar,above:true);
            row.Add(bar);
            void Segment(double ratio, string css)
            {
                var segment = new VisualElement{pickingMode=PickingMode.Ignore};
                segment.style.width = Length.Percent((float)(ratio * 100));
                segment.AddToClassList(css);
                bar.Add(segment);
            }
            Segment(ship.yellowRatio,"victory-remaining");
            Segment(ship.redRatio,"victory-lost");
            Segment(ship.transparentRatio,"victory-initial");
            if (!restricted)
            {
                var stats=new VisualElement();
                stats.AddToClassList("victory-stats");
                heading.Add(stats);
                VictoryMetric(stats,"shots",Message("Shots fired","発射数","发射数","發射數"),ship.shotsFiredCount.ToString());
                VictoryMetric(stats,"hits",Message("Hits landed","命中数","命中数","命中數"),ship.hitsLandedCount.ToString());
                VictoryMetric(stats,"received",Message("Hits received","被弾数","被命中数","被命中數"),ship.hitsTakenCount.ToString());
                VictoryMetric(stats,"dp-lost",Message("DP lost","損失 DP","损失 DP","損失 DP"),(-ship.damagePointLost).ToString("0.0;−0.0;0.0"));
                VictoryMetric(stats,"dp-inflicted",Message("Inflicted DP","与損害 DP","造成 DP 损失","造成 DP 損失"),$"{ship.damagePointInflicted:0.0}");
            }
        }
        plans.Populate(list,images);
        return column;
    }
}
}
