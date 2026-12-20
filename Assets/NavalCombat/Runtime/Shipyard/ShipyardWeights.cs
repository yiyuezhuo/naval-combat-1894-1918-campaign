using NavalCombatCore;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class ShipyardController
{
    void Weights(VisualElement parent)
    {
        if (Ship.type == ShipType.LandBattery)
        {
            Section(parent, S("Weight.Land"));
            return;
        }

        var total = new Label { name = "requiredTonnage" };
        total.AddToClassList("yard-weight-total");
        parent.Add(total);
        var margin = new Label { name = "tonnageMargin" };
        margin.AddToClassList("yard-weight-margin");
        parent.Add(margin);

        ShipWeightEstimate weight = null;
        refresh.Add(() =>
        {
            weight = Ship.EstimateWeight();
            total.text = S("Weight.Total", weight.RequiredTons, weight.DisplacementTons);
            margin.EnableInClassList("yard-overweight", weight.IsOverweight);
            double difference = Math.Abs(weight.MarginTons);
            margin.text = S(weight.IsOverweight ? "Weight.Over" : "Weight.Spare",
                difference is > 0 and < .1 ? "<0.1" : S("Weight.Value", difference));
        });

        var machinery = EnumField(parent, S("Weight.Plant"), Ship.authoring.machinery, v => Ship.authoring.machinery = v);
        machinery.name = "designMachinery";
        var load = Number(parent, S("Weight.Load"), () => Ship.authoring.fuelLoadTons ?? weight?.FuelTons ?? 0,
            v => Ship.authoring.fuelLoadTons = v, id:"fuelLoadTons");
        load.formatString = "0.0";
        var auto = new Toggle(S("Automatic")) { name = "autoFuelLoad", value = !Ship.authoring.fuelLoadTons.HasValue };
        auto.AddToClassList("yard-auto");
        load.parent.Add(auto);
        auto.RegisterValueChangedCallback(e =>
        {
            Ship.authoring.fuelLoadTons = e.newValue ? null : weight.FuelTons;
            Changed();
        });
        var capacity = new Label();
        capacity.AddToClassList("yard-caption");
        parent.Add(capacity);
        refresh.Add(() =>
        {
            load.SetEnabled(!Inspecting && !auto.value);
            capacity.text = weight.FuelCapacityTons is double tons
                ? S("Weight.Capacity", tons) : S("Weight.UnknownCapacity");
            capacity.EnableInClassList("yard-error", weight.FuelTons > weight.FuelCapacityTons);
        });

        Section(parent, S("Weight.Components"));
        void Component(string key, Func<double> tons)
        {
            var row = Row(parent);
            row.AddToClassList("yard-weight-row");
            var label = new Label(S("Weight." + key));
            label.AddToClassList("yard-weight-name");
            var track = new VisualElement();
            track.AddToClassList("yard-weight-track");
            var bar = new VisualElement();
            bar.AddToClassList("yard-weight-bar");
            track.Add(bar);
            var share = new Label();
            share.AddToClassList("yard-weight-share");
            var value = new Label { name = "tons" + key };
            row.Add(label);
            row.Add(track);
            row.Add(share);
            row.Add(value);
            refresh.Add(() =>
            {
                if (key == "Machinery") label.text = S("Weight.Machinery", EnumLabel(weight.Machinery));
                var amount = tons();
                var percent = weight.RequiredTons > 0 ? 100 * amount / weight.RequiredTons : 0;
                value.text = S("Weight.Value", amount);
                share.text = percent is > 0 and < .1 ? "<0.1%" : S("Weight.Value", percent) + "%";
                bar.style.width = Length.Percent((float)percent);
            });
        }
        Component("Hull", () => weight.HullAndFittingsTons);
        Component("Machinery", () => weight.MachineryTons);
        Component("Fuel", () => weight.FuelTons);
        Component("Armor", () => weight.ArmorTons);
        Component("Mounts", () => weight.GunMountsTons);
        Component("Ammo", () => weight.GunAmmunitionTons);
        Component("Rapid", () => weight.RapidFireTons);
        Component("Launchers", () => weight.TorpedoLaunchersTons);
        Component("Torpedoes", () => weight.TorpedoesTons);
        Component("Misc", () => weight.MiscellaneousTons);

        if (Ship.batteryRecords.Count == 0) return;
        Section(parent, S("Weight.MountDetail"));
        foreach (var (battery, index) in Ship.batteryRecords.Select((b, i) => (b, i)))
        {
            var heading = Row(parent);
            heading.AddToClassList("yard-weight-heading");
            var title = new Label(DisplayName(battery.name));
            title.AddToClassList("yard-weight-name");
            heading.Add(title);
            heading.Add(new Label(S("Weight.Mount")));
            heading.Add(new Label(S("Weight.Ammo")));
            void Detail(string name, int number)
            {
                var row = Row(parent);
                row.AddToClassList("yard-weight-row");
                var label = new Label(name);
                label.AddToClassList("yard-weight-name");
                row.Add(label);
                var mass = new Label();
                var ammo = new Label();
                row.Add(mass);
                row.Add(ammo);
                refresh.Add(() =>
                {
                    var group = weight.Batteries[index];
                    var (mountTons, ammoTons) = number < 0 ? (0d, group.AmmunitionTons) : group.Mounts[number];
                    mass.text = S("Weight.Value", mountTons);
                    ammo.text = S("Weight.Value", ammoTons);
                });
            }
            if (battery.mountLocationRecords.Count == 0) Detail(S("Weight.Unassigned"), -1);
            foreach (var (mount, number) in battery.mountLocationRecords.Select((m, i) => (m, i)))
                Detail($"#{number + 1}   {mount.mountLocationAcronym}   ×{mount.barrels}", number);
        }
    }
}
}
