using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    sealed class ReplayJournal : IDisposable
    {
        readonly NavalGame game;
        NavalReplayPlayer Player => game.Replay;
        NavalReplayLog Log => Player.Log;
        readonly VisualElement panel, list, feed, markers, overlay;
        readonly Button scope, older, newer, latest, rewind, only;
        readonly DropdownField filter;
        readonly Label title, details, empty;
        readonly ScrollView scroll;
        readonly List<Button> rows = new();
        readonly Rect originalViewport;
        bool open, dirty = true;
        int previousCount = -1, previousMajor = -1, previousSecond = -1;
        int? anchor;
        ReplayLogEntry reviewing;
        public ReplayLogEntry Focus { get; private set; }
        public string ToggleText => open ? Message("Hide log","ログを閉じる","收起日志","收起日誌")
            : Message("Battle log","戦闘ログ","战斗日志","戰鬥日誌");

        public ReplayJournal(NavalGame game, VisualElement body, VisualElement timeline)
        {
            this.game = game;
            originalViewport = game.World.ViewCamera.rect;
            panel = new VisualElement { name = "replayLog" };
            panel.style.display = DisplayStyle.None;
            body.Add(panel);
            var head = Bar(panel);
            filter = new DropdownField(new List<string> {
                Message("Battle log","戦闘ログ","战斗日志","戰鬥日誌"),
                Message("Major events","重要な出来事","重大事件","重大事件"),
                Message("Gunnery analysis","砲撃分析","射击分析","射擊分析"),
                Message("Ship reports","艦艇報告","舰艇报告","艦艇報告")
            }, 0) { name = "replayLogFilter" };
            head.Add(filter);
            filter.RegisterValueChangedCallback(_ => Select((ReplayLogFilter)filter.index, Log.Ship));
            scope = game.ActionButton(head, "", () => Select(Log.Filter, Log.Ship != null ? null : game.replaySelection));
            scope.name = "replayLogScope";
            var toggle = game.ActionButton(head, "×", Toggle);
            toggle.tooltip = Message("Close log","ログを閉じる","收起日志","收起日誌");
            toggle.name = "replayLogClose";
            list = new VisualElement { name = "replayLogList" };
            panel.Add(list);
            empty = new Label { name = "replayLogEmpty" };
            list.Add(empty);
            list.RegisterCallback<GeometryChangedEvent>(_ => Resize());
            list.RegisterCallback<WheelEvent>(e => { Browse(e.delta.y > 0 ? 1 : -1); e.StopPropagation(); });
            var nav = Bar(panel);
            newer = game.ActionButton(nav, Message("Newer","新しい","较新","較新"), () => Browse(-rows.Count));
            latest = game.ActionButton(nav, "", Reset);
            latest.name = "replayLatest";
            older = game.ActionButton(nav, Message("Older","古い","较早","較早"), () => Browse(rows.Count));
            older.name = "replayOlder";
            title = new Label { name = "replayDetailTitle" };
            panel.Add(title);
            scroll = new ScrollView { name = "replayDetailScroll" };
            details = new Label { name = "replayDetailText", enableRichText = false };
            scroll.Add(details);
            panel.Add(scroll);
            var actions = Bar(panel);
            rewind = game.ActionButton(actions, Message("Replay from −5 s","5秒前から再生","从前 5 秒回看","從前 5 秒回看"), Review);
            rewind.name = "replayReview";
            only = game.ActionButton(actions, "", () =>
            {
                var entry = Focus;
                Select(Log.Filter, entry.Target);
                Inspect(entry);
            });
            only.name = "replayLogOnly";
            markers = new VisualElement { name = "replayMarkers", pickingMode = PickingMode.Ignore };
            timeline.Add(markers);
            markers.RegisterCallback<GeometryChangedEvent>(_ => previousMajor = -1);
            overlay = new VisualElement { name = "replayEngagement", pickingMode = PickingMode.Ignore };
            overlay.StretchToParentSize();
            overlay.generateVisualContent += Paint;
            game.replayMap.Insert(0, overlay);
            game.replayMap.RegisterCallback<GeometryChangedEvent>(_ => Resize());
            feed = new VisualElement { name = "replayFeed", pickingMode = PickingMode.Ignore };
            body.Add(feed);
        }

        static VisualElement Bar(VisualElement parent)
        {
            var row = new VisualElement();
            row.AddToClassList("replay-log-bar");
            parent.Add(row);
            return row;
        }

        public void Dispose() => game.World.ViewCamera.rect = originalViewport;

        void Resize()
        {
            if (game.journal != this || !open || !(list.layout.height > 0)) return;
            var rect = originalViewport;
            rect.width *= game.replayMap.layout.width / game.replayPanel.layout.width;
            if (rect.width > 0) game.World.ViewCamera.rect = rect;
            int count = Mathf.Clamp(Mathf.FloorToInt(list.layout.height / 54f), 1, 24);
            if (rows.Count == count) return;
            while (rows.Count > count)
            {
                rows[^1].RemoveFromHierarchy();
                rows.RemoveAt(rows.Count - 1);
            }
            while (rows.Count < count)
            {
                int i = rows.Count;
                var b = game.ActionButton(list, "", () => Inspect((ReplayLogEntry)rows[i].userData));
                b.name = "replayEntry" + i;
                b.AddToClassList("replay-entry");
                var heading = new Label { pickingMode = PickingMode.Ignore };
                heading.AddToClassList("replay-entry-heading");
                b.Add(heading);
                var pair = new VisualElement { pickingMode = PickingMode.Ignore };
                pair.AddToClassList("replay-pair");
                pair.Add(new Label { pickingMode = PickingMode.Ignore, enableRichText = false });
                var arrow = new Label("→") { pickingMode = PickingMode.Ignore };
                arrow.AddToClassList("replay-arrow");
                pair.Add(arrow);
                pair.Add(new Label { pickingMode = PickingMode.Ignore, enableRichText = false });
                b.Add(pair);
                rows.Add(b);
            }
            dirty = true;
        }

        public void Toggle()
        {
            open = !open;
            panel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            feed.style.display = open ? DisplayStyle.None : DisplayStyle.Flex;
            if (!open)
            {
                game.World.ViewCamera.rect = originalViewport;
                if (Log.Ship != null) Log.Select(Log.Filter);
            }
            Reset();
        }

        public void MapPick(ShipLog ship)
        {
            if (open) Select(Log.Filter, ship);
        }

        void Select(ReplayLogFilter mode, ShipLog ship)
        {
            Log.Select(mode, ship);
            filter.SetValueWithoutNotify(filter.choices[(int)mode]);
            Reset();
        }

        public void Reset()
        {
            anchor = null;
            Focus = reviewing = null;
            previousCount = previousMajor = previousSecond = -1;
            dirty = true;
            overlay.MarkDirtyRepaint();
        }

        void Browse(int amount)
        {
            int next = (anchor ?? Log.Count) - amount;
            anchor = next >= Log.Count ? null : Math.Min(Log.Count, Math.Max(rows.Count, next));
            dirty = true;
        }

        void Inspect(ReplayLogEntry entry)
        {
            if (!open) Toggle();
            if (entry.Major && Log.Filter is ReplayLogFilter.Gunnery or ReplayLogFilter.Reports)
                Select(ReplayLogFilter.Major, Log.Ship);
            Focus = entry;
            // Keep the selected row in view even when new entries arrive at high speed.
            int i = 0;
            while (i < Log.Count && Log[i] != entry) ++i;
            if (i < Log.Count)
            {
                int top = Log.Count - (anchor ?? Log.Count);
                if (i < top || i >= top + rows.Count) top = Math.Max(0, i - 1);
                anchor = Log.Count - top;
            }
            dirty = true;
            scroll.scrollOffset = Vector2.zero;
            overlay.MarkDirtyRepaint();
        }

        void Review()
        {
            if (Focus == null) return;
            var e = Focus;
            Reset();
            reviewing = e;
            Player.Review(e);
            game.ResetReplayEffects();
            if (e.Target.IsOnMap() && Player.Display.CanDisplay(e.Target))
            {
                game.World.Follow = false;
                game.World.CenterOn(e.Target, 2400);
            }
            game.SyncReplay();
        }

        public void Sync()
        {
            int second = (int)Player.Seconds;
            // Direct seeks from the runtime API can also move the visible prefix backwards.
            if (second < previousSecond || Log.Count < previousCount) Reset();
            if (reviewing == null && Log.Ship != null && !Player.Display.CanDisplay(Log.Ship) && Log.Count == 0)
                Select(Log.Filter, null);
            if (reviewing != null && reviewing.Time <= Player.Display.GameState.scenarioState.dateTime)
            {
                var e = reviewing;
                reviewing = null;
                Inspect(e);
            }
            if (previousMajor != Log.MajorCount) UpdateMarkers();
            if (!open && (dirty || second != previousSecond || previousMajor != Log.MajorCount)) UpdateFeed();
            if (open && (dirty || previousCount != Log.Count)) UpdateRows();
            if (open && (dirty || previousSecond != second))
            {
                scope.text = Log.Ship == null ? Message("All ships","全艦","全部舰艇","全部艦艇")
                    : reviewing != null && !Player.Display.CanDisplay(Log.Ship) ? Message("Contact","接触艦","接触目标","接觸目標")
                    : Log.Ship.GetMemberName();
                scope.SetEnabled(Log.Ship != null || game.replaySelection != null);
                scope.EnableInClassList("command-selected", Log.Ship != null);
                scope.tooltip = Log.Ship != null ? Message("Show all ships","全艦を表示","显示全部舰艇","顯示全部艦艇")
                    : Message("Select a ship on the map","マップで艦を選択","在地图上选择舰艇","在地圖上選擇艦艇");
            }
            previousCount = Log.Count;
            previousMajor = Log.MajorCount;
            previousSecond = second;
            dirty = false;
        }

        string Clock(ReplayLogEntry e) => Player.Display.ToScenarioTime(e.Time).ToString("HH:mm:ss");
        static string Attacker(ReplayLogEntry e) => e.Shooter?.GetMemberName() ??
            (e.Kind is ReplayLogKind.Battery or ReplayLogKind.Rapid or ReplayLogKind.Torpedo
                ? Message("Unknown","不明","未知","未知") : null);
        static string Pair(ReplayLogEntry e) => Attacker(e) is string name
            ? name + " → " + e.Target.GetMemberName() : e.Target.GetMemberName();

        static string Kind(ReplayLogEntry e) => e.Kind switch
        {
            ReplayLogKind.Battery => Message("Gun hit","砲弾命中","舰炮命中","艦砲命中"),
            ReplayLogKind.Rapid => Message("Rapid-fire hit","速射砲命中","速射炮命中","速射砲命中"),
            ReplayLogKind.Torpedo => Message("Torpedo hit","魚雷命中","鱼雷命中","魚雷命中"),
            ReplayLogKind.Explosion => Message("Explosion","爆発","爆炸","爆炸"),
            ReplayLogKind.Loss => Message("Sunk","沈没","沉没","沉沒"),
            ReplayLogKind.Condition => NavalText.Instance.GetEnum(e.Condition.Value),
            ReplayLogKind.Report => Message("Ship report","艦艇報告","舰艇报告","艦艇報告"),
            _ => e.Rapid ? Message("Rapid fire","速射砲","速射炮","速射砲") : Message("Guns","艦砲","舰炮","艦砲")
        };

        static string Summary(ReplayLogEntry e)
        {
            if (e.Kind == ReplayLogKind.Salvo)
                return $"{Kind(e)}   {e.Inches:0.##}″   ·   {e.RoundsHit}/{e.Count}   ({(double)e.RoundsHit/e.Count:P0})";
            string count = e.Count > 1 ? $" ×{e.Count}" : "";
            string dp = e.Hits.Count > 0 ? $"   ·   {e.Hits.Sum(h => h.Damage):#,0.##} DP" : "";
            return Kind(e) + count + dp;
        }

        static string Describe(ReplayLogEntry e)
        {
            if (e.Report != null) return e.Report;
            if (e.Kind == ReplayLogKind.Salvo)
                return $"{Message("Hits / shots","命中 / 発射","命中 / 发射","命中 / 發射")}   {e.RoundsHit}/{e.Count}   ({(double)e.RoundsHit/e.Count:P0})\n" +
                    $"{Kind(e)} {e.Inches:0.##}″   ·   {Message("Mean range","平均距離","平均射距","平均射距")}   {e.Yards:#,0} yd";
            if (e.Condition != null)
                return Message("At recorded fix","記録時点","航迹采样时","航跡取樣時") + " · " + Kind(e);
            if (e.Hits.Count > 0)
                return string.Join("\n", e.Hits.Select((hit, i) =>
                {
                    string part = hit.Armor.HasValue ? NavalText.Instance.GetEnum(hit.Armor.Value)
                        : hit.Merchant.HasValue ? NavalText.Instance.GetEnum(hit.Merchant.Value) : Kind(e);
                    if (hit.Penetration.HasValue) part += " · " + NavalText.Instance.GetEnum(hit.Penetration.Value);
                    return (e.Count > 1 ? $"{i+1}. " : "") + $"{part} · {hit.Damage:0.##} DP";
                }));
            return e.Loss switch
            {
                SinkingKind.Structural => Message("Structural failure","船体構造破壊","舰体结构损毁","艦體結構損毀"),
                SinkingKind.Flooding => Message("Flooding","浸水","进水","進水"),
                SinkingKind.Capsize => Message("Capsized","転覆","倾覆","傾覆"),
                SinkingKind.Settling => Message("Foundered","沈下","下沉","下沉"),
                SinkingKind.Explosion => Message("Sunk by explosion","爆発による沈没","因爆炸沉没","因爆炸沉沒"),
                _ when e.Explosion == Catastrophe.Magazine => Message("Magazine explosion","弾薬庫爆発","弹药库爆炸","彈藥庫爆炸"),
                _ when e.Explosion == Catastrophe.Cargo => Message("Cargo explosion","積荷爆発","货物爆炸","貨物爆炸"),
                _ => Summary(e)
            };
        }

        void UpdateRows()
        {
            int offset = Log.Count - (anchor ?? Log.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                var button = rows[i];
                int index = offset + i;
                button.style.display = index < Log.Count ? DisplayStyle.Flex : DisplayStyle.None;
                if (index >= Log.Count) continue;
                var entry = Log[index];
                button.EnableInClassList("inspected", entry == Focus);
                if (ReferenceEquals(button.userData, entry)) continue;
                button.userData = entry;
                var heading = (Label)button[0];
                heading.enableRichText = false;
                heading.text = Clock(entry) + "     " + (entry.Report ?? Summary(entry));
                heading.EnableInClassList("major", entry.Major);
                var pair = button[1];
                var from = Attacker(entry);
                SetShip((Label)pair[0], entry.Shooter, from);
                pair[1].style.display = from == null ? DisplayStyle.None : DisplayStyle.Flex;
                SetShip((Label)pair[2], entry.Target, entry.Target.GetMemberName());
                button.tooltip = entry.Report ?? Pair(entry);
            }
            empty.style.display = Log.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            empty.text = Log.Filter == ReplayLogFilter.Reports && Player.Display.HasPlayerFog
                ? Message("Free-text reports are hidden under fog of war.","戦場の霧が有効な間は自由記述の報告を表示しません。",
                    "战争迷雾开启期间不显示自由文本报告。","戰爭迷霧開啟期間不顯示自由文字報告。")
                : Message("No records yet","まだ記録がありません","当前时间前暂无记录","目前時間前暫無記錄");
            older.SetEnabled(offset + rows.Count < Log.Count);
            newer.SetEnabled(offset > 0);
            latest.text = anchor.HasValue ? Message("Latest","最新へ","回到最新","回到最新") + (offset > 0 ? $"  (+{offset})" : "")
                : $"{Log.Count:#,0}  " + Message("entries","件","条记录","條記錄");
            latest.SetEnabled(anchor.HasValue);
            if (!dirty) return;
            title.text = Focus == null ? (reviewing == null ? Message("Select an event","記録を選択","请选择事件","請選擇事件")
                : Message("Reviewing · 1×","再生中 · 1×","回看中 · 1×","回看中 · 1×")) : Clock(Focus) + "   " + Pair(Focus);
            title.tooltip = title.text;
            details.text = Focus == null ? "" : Describe(Focus);
            rewind.SetEnabled(Focus != null);
            only.text = Focus == null ? Message("This ship","この艦","仅此舰","僅此艦")
                : Message("Only ","この艦のみ ","只看 ","只看 ") + Focus.Target.GetMemberName();
            only.SetEnabled(Focus != null && Log.Ship != Focus.Target);

            void SetShip(Label label, ShipLog ship, string name)
            {
                label.style.display = name == null ? DisplayStyle.None : DisplayStyle.Flex;
                label.text = name;
                bool blue = ship != null && game.World.IsBlueSide(ship);
                label.EnableInClassList("blue", blue);
                label.EnableInClassList("red", ship != null && !blue);
            }
        }

        void UpdateFeed()
        {
            int visible = 0;
            for (int i = 0; i < Math.Min(2, Log.MajorCount); ++i)
            {
                var e = Log.Major(i);
                if ((Player.Display.GameState.scenarioState.dateTime - e.Time).TotalSeconds >= 10) break;
                if (i >= feed.childCount)
                {
                    int index = i;
                    game.ActionButton(feed, "", () => Inspect((ReplayLogEntry)feed[index].userData));
                }
                var button = (Button)feed[i];
                button.userData = e;
                button.text = $"{Clock(e)}   {e.Target.GetMemberName()}   ·   {Kind(e)}" + (e.Count > 1 ? $" ×{e.Count}" : "");
                ++visible;
            }
            for (int i = 0; i < feed.childCount; ++i)
                feed[i].style.display = i < visible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void UpdateMarkers()
        {
            markers.Clear();
            float width = markers.layout.width;
            if (!(width > 0) || Player.Tape.Duration == 0) return;
            float X(ReplayLogEntry e) => width * (float)((e.Time - Player.Tape.Start).TotalSeconds / Player.Tape.Duration);
            for (int i = 0; i < Log.MajorCount;)
            {
                var e = Log.Major(i++);
                float x = X(e);
                int count = 1;
                while (i < Log.MajorCount && x - X(Log.Major(i)) < 13) { ++count; ++i; }
                var button = game.ActionButton(markers, "", () => Inspect(e));
                button.AddToClassList("replay-marker");
                button.EnableInClassList("cluster", count > 1);
                button.style.left = x - 6;
                button.tooltip = $"{Clock(e)}   {e.Target.GetMemberName()} · {Kind(e)}" + (count > 1 ? $"  (+{count-1})" : "");
            }
        }

        public void DrawFocus()
        {
            if (Focus != null) overlay.MarkDirtyRepaint();
        }

        void Paint(MeshGenerationContext context)
        {
            if (Focus == null || game.journal != this) return;
            var painter = context.painter2D;
            painter.strokeColor = new Color32(255, 194, 99, 255);
            painter.lineWidth = 2;
            Vector2? Mark(ShipLog ship)
            {
                if (ship == null || !Player.Display.CanDisplay(ship) || !ship.IsOnMap() && ship.loss == null) return null;
                var p = game.World.ViewCamera.WorldToScreenPoint(game.World.DisplayPosition(ship));
                if (p.z <= 0) return null;
                var at = overlay.WorldToLocal(RuntimePanelUtils.ScreenToPanel(overlay.panel, new Vector2(p.x, Screen.height-p.y)));
                painter.BeginPath();
                if (ship.loss != null)
                {
                    painter.MoveTo(at + new Vector2(-6, -6)); painter.LineTo(at + new Vector2(6, 6));
                    painter.MoveTo(at + new Vector2(6, -6)); painter.LineTo(at + new Vector2(-6, 6));
                }
                painter.Arc(at, 13, Angle.Degrees(0), Angle.Degrees(360));
                painter.Stroke();
                return at;
            }
            var from = Mark(Focus.Shooter);
            var to = Mark(Focus.Target);
            if (from == null || to == null) return;
            painter.lineWidth = 1.5f;
            painter.BeginPath();
            painter.MoveTo(from.Value);
            painter.LineTo(to.Value);
            painter.Stroke();
        }
    }
}
