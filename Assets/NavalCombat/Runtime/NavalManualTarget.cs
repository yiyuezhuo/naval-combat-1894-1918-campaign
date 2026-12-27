using NavalCombat.Application;
using NavalCombat.Avalonia.Resources;
using NavalCombatCore;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    void OpenManualTarget(ShipLog ship, ShipLog target)
    {
        var body = new VisualElement { name = "manualTarget" };
        body.AddToClassList("grow");
        var targetName = NavalDisplayNames.Ship(target);
        var bearing = MeasureStats.MeasureApproximation(ship, target).observerToTargetBearingRelativeToBowDeg;
        var facing = NavalUtils.GetBatterySide(bearing);
        var edits = new List<Action<ManualTargetOrders>>();

        void Warning(string key)
        {
            var warning = Text(L(key), "analysis-status");
            warning.name = key;
            warning.AddToClassList("analysis-warning");
            body.Add(warning);
        }
        if (ship.doctrine.GetFireAutomaticType() == AutomaticType.Automatic)
            Warning("ManualTargetFireWarning");
        if (ship.doctrine.GetAmmunitionSwitchAutomaticType() == AutomaticType.Automatic)
            Warning("ManualTargetAmmoWarning");

        var header = new VisualElement();
        header.AddToClassList("target-columns");
        header.Add(Text(L("ManualTargetStation"), "target-station"));
        header.Add(Text(U("Ui.Firing Target"), "target-choice"));
        header.Add(Text(L("ManualTargetAmmo"), "target-ammo"));
        body.Add(header);
        var list = new ScrollView { name = "manualTargetList" };
        list.AddToClassList("grow");
        body.Add(list);

        void Assign(VisualElement parent)
        {
            foreach (var field in parent.Query<DropdownField>(className: "target-assignable").ToList())
                field.index = 1;
        }

        VisualElement Group(string title)
        {
            var group = new VisualElement();
            var heading = new VisualElement();
            heading.AddToClassList("target-group");
            heading.Add(Text(title, "target-group-name"));
            ActionButton(heading, L("ManualTargetGroup"), () => Assign(group), false);
            group.Add(heading);
            list.Add(group);
            return group;
        }

        VisualElement Station(VisualElement group, string id, string label, ShipLog current, bool operational,
            Action<ManualTargetOrders, bool> set, bool inArc = true, bool canAssign = true)
        {
            var row = new VisualElement { name = id };
            row.AddToClassList("target-station-row");
            var caption = new VisualElement();
            caption.AddToClassList("target-station");
            caption.Add(Text(label, "target-label"));
            if (!operational || !inArc)
                caption.Add(Text(U(!operational ? "Ui.Archive.Unavailable" : "Ui.TorpedoAnalysis.Arc"), "target-reason"));
            row.Add(caption);

            var choices = new List<string> { L("ManualTargetNone") };
            if (canAssign) choices.Add(targetName);
            if (current != null && (current != target || !canAssign))
                choices.Add(L("ManualTargetKeep", NavalDisplayNames.Ship(current)));
            int initial = current == null ? 0 : choices.Count - 1;
            var field = new DropdownField(choices, initial);
            field.AddToClassList("target-choice");
            if (operational && canAssign)
            {
                field.AddToClassList("target-assignable");
                group.Q<Button>().SetEnabled(true);
            }
            field.SetEnabled(operational && choices.Count > 1);
            field.RegisterValueChangedCallback(_ => field.EnableInClassList("target-changed", field.index != initial));
            row.Add(field);
            edits.Add(orders =>
            {
                if (field.index != initial) set(orders, field.index == 1);
            });
            group.Add(row);
            return row;
        }

        void Ammunition(VisualElement row, MountStatusRecord gun, BatteryAmmunitionRecord store)
        {
            var types = BatteryAmmunitionRecord.ammunitionTypeAcronymMap.Keys
                .Where(type => type == gun.ammunitionType || store.GetValue(type) > 0).ToList();
            var values = types.Select(type => $"{GetAmmunitionAcronym(type)}  ×{store.GetValue(type):N0}").ToList();
            int initial = types.IndexOf(gun.ammunitionType);
            var field = new DropdownField(values, initial);
            field.AddToClassList("target-ammo");
            field.SetEnabled(gun.IsOperational() && types.Count > 1);
            field.RegisterValueChangedCallback(_ => field.EnableInClassList("target-changed", field.index != initial));
            row.Add(field);
            edits.Add(orders =>
            {
                if (field.index != initial) orders.Ammunition[gun] = types[field.index];
            });
        }

        foreach (var (battery, i) in ship.batteryStatus.Select((b, i) => (b, i)))
        {
            if (battery.mountStatus.Count == 0 && battery.fireControlSystemStatusRecords.Count == 0) continue;
            var record = battery.GetBatteryRecord();
            bool unlocked = !battery.IsChangeTargetBlocked();
            var group = Group($"B{i + 1}  ·  {NavalDisplayNames.Global(record.name)}  ·  {record.shellSizeInch:0.##}″");
            foreach (var (director, j) in battery.fireControlSystemStatusRecords.Select((d, j) => (d, j)))
                Station(group, $"director-{i}-{j}", $"{L("FireControl")} #{j + 1}", director.GetTarget(),
                    unlocked && director.IsOperational(), (orders, assign) => orders.Directors[director] = assign);
            foreach (var (gun, j) in battery.mountStatus.Select((g, j) => (g, j)))
            {
                var label = $"#{j + 1}  ·  {NavalText.Instance.GetEnum(gun.GetMountLocation())}  ×{gun.barrels}";
                var row = Station(group, $"gun-{i}-{j}", label, gun.GetFiringTarget(), unlocked && gun.IsOperational(),
                    (orders, assign) => orders.Guns[gun] = assign, gun.MountRecord.IsInArc(bearing));
                Ammunition(row, gun, battery.ammunition);
            }
        }

        foreach (var (battery, i) in ship.rapidFiringStatus.Select((b, i) => (b, i)))
        {
            var group = Group($"RF{i + 1}  ·  {NavalDisplayNames.Global(battery.GetRapidFireBatteryRecord().name)}");
            foreach (var side in new[] { RapidFiringBatteryLocation.Port, RapidFiringBatteryLocation.Starboard })
            {
                var current = battery.targettingRecords.FirstOrDefault(r => r.location == side)?.GetTarget();
                int barrels = battery.GetAvailableBarrels(side);
                Station(group, $"rapid-{i}-{side}", $"{NavalText.Instance.GetEnum(side)}  ×{barrels}", current,
                    barrels > 0, (orders, assign) => orders.RapidFire[(battery, side)] = assign,
                    inArc: side == facing, canAssign: side == facing);
            }
        }

        if (ship.torpedoSectorStatus.mountStatus.Count > 0)
        {
            var group = Group(L("Torpedoes"));
            foreach (var (mount, i) in ship.torpedoSectorStatus.mountStatus.Select((m, i) => (m, i)))
            {
                var label = $"{L("BolTube", i + 1)}  ·  {NavalText.Instance.GetEnum(mount.MountRecord.mountLocation)}  ×{mount.barrels}";
                Station(group, $"torpedo-{i}", label, mount.GetFiringTarget(), mount.IsOperational(),
                    (orders, assign) => orders.Torpedoes[mount] = assign);
            }
        }

        if (edits.Count == 0) list.Add(Text(L("ManualTargetEmpty")));
        var error = Text("", "validation-error");
        body.Add(error);
        var page = PushDialog($"{L("ManualTarget")} — {NavalDisplayNames.Ship(ship)} → {targetName}", body, size: "large");
        var cancel = page.Actions.Q<Button>();
        cancel.text = L("Cancel");
        var all = ActionButton(page.Actions, L("ManualTargetAll"), () => Assign(list), list.Q(className: "target-assignable") != null);
        all.name = "manualTargetAll";
        var clear = ActionButton(page.Actions, L("ManualTargetClear"), () =>
        {
            foreach (var field in list.Query<DropdownField>(className: "target-choice").ToList())
                if (field.enabledSelf) field.index = 0;
        }, edits.Count > 0);
        clear.name = "manualTargetClear";
        cancel.BringToFront();
        var apply = ActionButton(page.Actions, L("Apply"), () =>
        {
            try
            {
                var orders = new ManualTargetOrders();
                foreach (var edit in edits) edit(orders);
                Session.SetManualTargets(ship.objectId, target.objectId, orders);
                CloseDialog();
                RefreshSelection(true);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { error.text = e.Message; }
        }, edits.Count > 0);
        apply.name = "manualTargetApply";
        if (apply.enabledSelf) apply.Focus();
    }
}
