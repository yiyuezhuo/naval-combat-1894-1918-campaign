using CoreUtils;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    VisualElement BuildVictoryReport()
    {
        var status=Session.Victory ?? VictoryStatus.Generate(Session.GameState);var body=new VisualElement{name="victoryReport"};
        body.AddToClassList("grow");var tabs=new TabView();body.Add(tabs);
        var summary=new Tab(Message("Summary","概要","汇总","彙總"));var detail=new Tab(Message("Detail","詳細","逐舰详情","逐艦詳情"));tabs.Add(summary);tabs.Add(detail);
        var summaryScroll=new ScrollView();summaryScroll.AddToClassList("grow");summary.Add(summaryScroll);
        var legend = Text(Message("Yellow: remaining · Red: damage in this battle · Empty: initial damage","黄：残存 · 赤：今回損害 · 空：初期損害","黄色：剩余 · 红色：本场新增损伤 · 空白：初始损伤","黃色：剩餘 · 紅色：本場新增損傷 · 空白：初始損傷"), "victory-legend");
        detail.Add(legend);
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
            var column = VictoryDetailColumn(side, restricted);
            if (side.sideObjectId == Session.PlayerRootGroupId) columns.Insert(0, column);
            else columns.Add(column);
        }
        if (columns.childCount > 1) columns[0].AddToClassList("victory-divider");
        return body;
    }

    VisualElement VictoryDetailColumn(SideVictoryStatus side, bool restricted)
    {
        var column = new VisualElement();
        column.AddToClassList("victory-side");
        var header = new VisualElement();
        header.AddToClassList("victory-heading");
        column.Add(header);
        header.Add(Text(side.name, "title"));
        string sunk = Message("Sunk","沈没","沉没","沉沒");
        header.Add(Text($"{sunk}  {side.shipDetailItems.Count(s => s.isSunk)} / {side.shipDetailItems.Count}", "victory-count"));

        var list = new ScrollView();
        list.AddToClassList("grow");
        column.Add(list);
        foreach (var ship in side.shipDetailItems)
        {
            var row = new VisualElement();
            row.AddToClassList("victory-ship");
            list.Add(row);
            var label = ship.isSunk ? ship.name + " · " + sunk : ship.name;
            var log = EntityManager.Instance.Get<ShipLog>(ship.shipObjectId);
            TextElement title;
            if (log != null && Session.CanInspect(log))
            {
                var link = ActionButton(row, label, () => OpenShipState(log));
                link.name = "reportShipState-" + ship.shipObjectId;
                link.tooltip = U("Ui.Ship State");
                link.AddToClassList("dossier-inline-link");
                title = link;
            }
            else
            {
                title = new Label(label);
                row.Add(title);
            }
            title.AddToClassList("section-title");
            title.EnableInClassList("sunk", ship.isSunk);
            var bar = new VisualElement();
            bar.AddToClassList("victory-damage");
            row.Add(bar);
            void Segment(double ratio, Color color)
            {
                var segment = new VisualElement();
                segment.style.width = Length.Percent((float)(ratio * 100));
                segment.style.backgroundColor = color;
                bar.Add(segment);
            }
            Segment(ship.yellowRatio, new Color(.82f,.7f,.22f));
            Segment(ship.redRatio, new Color(.75f,.24f,.2f));
            Segment(ship.transparentRatio, Color.clear);
            string damage = $"{Message("Damage","損害","损伤","損傷")} · {ship.initialDamageRatio:P1} → {ship.currentDamageRatio:P1}";
            if (!restricted)
            {
                damage += $"   {Message("Shots / hits / received","発射 / 命中 / 被弾","发射 / 命中 / 被命中","發射 / 命中 / 被命中")} · {ship.shotsFiredCount} / {ship.hitsLandedCount} / {ship.hitsTakenCount}";
                damage += $"\nDP −{ship.damagePointLost:0.0}   {Message("Inflicted DP","与損害 DP","造成 DP 损失","造成 DP 損失")} · {ship.damagePointInflicted:0.0}";
            }
            row.Add(Text(damage));
        }
        return column;
    }
}
}
