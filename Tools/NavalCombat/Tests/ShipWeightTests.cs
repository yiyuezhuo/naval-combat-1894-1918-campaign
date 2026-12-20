using NavalCombat.Application.Editing;
using NavalCombatCore;
using Xunit.Abstractions;

namespace NavalCombat.Tests;

public sealed class ShipWeightTests(ITestOutputHelper output)
{
    static ShipClass Example() => new()
    {
        type = ShipType.Battleship, referenceYear = 1905, displacementTons = 15000,
        lengthFoot = 420, beamFoot = 75, draftFoot = 26, speedKnots = 18, complementMen = 750,
        armorRating = new() { mainBelt = new() { actualInch = 9 } },
        batteryRecords = { new()
        {
            shellSizeInch = 6, shellWeightPounds = 100, ammunitionCapacity = 480,
            mountLocationRecords = { new() { barrels = 2 }, new() { barrels = 1, gunMounting = GunMounting.Casemate } }
        } },
        rapidFireBatteryRecords = { new() { barrelsLevelPort = { 3, 2 }, barrelsLevelStarboard = { 4, 1 } } },
        torpedoSector = new() { ammunitionCapacity = 8, mountLocationRecords = { new() { barrels = 2 } } }
    };

    [Fact]
    public void SumAndWarningUseUnroundedWeightsAtFixedDimensions()
    {
        var ship = Example();
        var w = ship.EstimateWeight();
        var parts = new[] { w.HullAndFittingsTons, w.MachineryTons, w.FuelTons, w.ArmorTons,
            w.GunMountsTons, w.GunAmmunitionTons, w.RapidFireTons, w.TorpedoLaunchersTons,
            w.TorpedoesTons, w.MiscellaneousTons };
        Assert.All(parts, x => Assert.True(x > 0));
        Assert.Equal(parts.Sum(), w.RequiredTons, 8);
        ship.displacementTons = w.RequiredTons;
        Assert.False(ship.EstimateWeight().IsOverweight);
        ship.displacementTons -= .01;
        Assert.True(ship.EstimateWeight().IsOverweight);
        Assert.Equal(-.01, ship.EstimateWeight().MarginTons, 8);
        Assert.Null(ship.authoring);
        ship.type = ShipType.LandBattery;
        Assert.False(ship.EstimateWeight().IsApplicable);
        Assert.False(ship.EstimateWeight().IsOverweight);
    }

    [Fact]
    public void CountsPhysicalMountsSharedMagazinesAndUndamagedLevelsOnce()
    {
        var ship = Example();
        var w = ship.EstimateWeight();
        var b = Assert.Single(w.Batteries);
        Assert.Equal(2, b.Mounts.Count);
        Assert.Equal(30, w.GunAmmunitionTons, 8);
        Assert.Equal(20, b.Mounts[0].AmmunitionTons, 8);
        Assert.Equal(10, b.Mounts[1].AmmunitionTons, 8);
        Assert.Equal(b.Mounts.Sum(m => m.MountTons), w.GunMountsTons, 8);
        ship.rapidFireBatteryRecords[0].barrelsLevelPort.Add(1);
        ship.torpedoSector.mountLocationRecords[0].reloadLimit++;
        ship.armorRating.mainBelt.effectInch = 12;
        Assert.Equal(w.RequiredTons, ship.EstimateWeight().RequiredTons);
        ship.armorRating.mainBelt.actualInch++;
        Assert.True(ship.EstimateWeight().ArmorTons > w.ArmorTons);
        ship.batteryRecords[0].mountLocationRecords.Clear();
        Assert.Equal(0, ship.EstimateWeight().GunMountsTons);
        Assert.Equal(w.GunAmmunitionTons, ship.EstimateWeight().GunAmmunitionTons);
        ship.torpedoSector.ammunitionCapacity = 0;
        Assert.Equal(0, ship.EstimateWeight().TorpedoesTons);
        Assert.Equal(w.TorpedoLaunchersTons, ship.EstimateWeight().TorpedoLaunchersTons);
    }

    [Fact]
    public void MachineryUsesChoiceThenLogThenYearAndRespondsToSpeed()
    {
        var ship = Example();
        var original = ship.EstimateWeight();
        Assert.Equal(DesignMachinery.Reciprocating, original.Machinery);
        ship.speedKnots++;
        Assert.True(ship.EstimateWeight().MachineryTons > original.MachineryTons);
        ship.referenceYear = 1906;
        var turbine = ship.EstimateWeight();
        Assert.Equal(DesignMachinery.SteamTurbine, turbine.Machinery);
        ship.engineDesc.english = "2-shaft VTE";
        var logged = ship.EstimateWeight();
        Assert.Equal(DesignMachinery.Reciprocating, logged.Machinery);
        Assert.True(logged.MachineryTons > turbine.MachineryTons);
        ship.authoring = new() { machinery = DesignMachinery.SteamTurbine };
        Assert.Equal(turbine.RequiredTons, ship.EstimateWeight().RequiredTons);
        ship.speedKnots = 0;
        Assert.Equal(0, ship.EstimateWeight().MachineryTons);
    }

    [Fact]
    public void FuelDistinguishesUnknownEmptyLimitedAndManualLoadsAndRoundTrips()
    {
        var ship = Example();
        var normal = ship.EstimateWeight();
        Assert.Null(normal.FuelCapacityTons);
        Assert.True(normal.FuelTons > 0);
        ship.oilTons = 0;
        Assert.Equal(normal.FuelTons, ship.EstimateWeight().FuelTons);
        ship.coalTons = 0;
        Assert.Equal(0, ship.EstimateWeight().FuelTons);
        ship.coalTons = 100;
        ship.oilTons = 50;
        Assert.Equal(150, ship.EstimateWeight().FuelTons);
        ship.coalTons = 2000;
        Assert.Equal(normal.FuelTons, ship.EstimateWeight().FuelTons);
        var editor = new ShipClassEditing();
        editor.Open(ship);
        var xml = YYZ.XmlUtils.ToXML(editor.Ship);
        Assert.DoesNotContain("<machinery>", xml);
        Assert.DoesNotContain("<fuelLoadTons", xml);
        editor.Ship.authoring.fuelLoadTons = 0;
        editor.Ship.authoring.machinery = DesignMachinery.SteamTurbine;
        editor.Open(editor.Duplicate("Copy"));
        var copy = editor.Ship.EstimateWeight();
        Assert.Equal(DesignMachinery.SteamTurbine, copy.Machinery);
        Assert.Equal(0, copy.FuelTons);
        Assert.Equal(2050, copy.FuelCapacityTons);
    }

    [Fact]
    public void CatalogComparison()
    {
        var catalog = new ShipClassFile(Path.Combine(AppContext.BaseDirectory, "TestData", "ShipClasses.xml"));
        var ships = catalog.Classes.Select(s => (Ship: s, W: s.EstimateWeight())).Where(x => x.W.IsApplicable).ToList();
        Assert.NotEmpty(ships);
        Assert.All(ships, x => Assert.True(double.IsFinite(x.W.RequiredTons) && x.W.RequiredTons > 0, x.Ship.name.english));
        var sample = ships.Where(x => x.W.DisplacementTons > 0).ToArray();
        var errors = sample.Select(x => (x.Ship.type, Error: -100 * x.W.MarginTons / x.W.DisplacementTons)).ToArray();
        void Report(string group, double[] e)
        {
            var absolute = e.Select(Math.Abs).OrderBy(v => v).ToArray();
            var median = (absolute[(e.Length-1)/2] + absolute[e.Length/2]) / 2;
            output.WriteLine($"{group} | {e.Length} | {e.Average():F1} | {absolute.Average():F1} | {median:F1} | {absolute.Count(v=>v<=10)} | {absolute.Count(v=>v<=20)} | {e.Count(v=>v>0)}");
        }
        output.WriteLine("Group | N | Bias % | MAPE % | Median abs % | <=10% | <=20% | Overweight");
        Report("All", errors.Select(x => x.Error).ToArray());
        foreach (var group in errors.GroupBy(x => x.type))
            Report(group.Key.ToString(), group.Select(x => x.Error).ToArray());
        foreach (var (ship,w) in sample.OrderByDescending(x => Math.Abs(x.W.MarginTons / x.W.DisplacementTons)))
            output.WriteLine($"{ship.name.english} | {w.DisplacementTons:F1} | {w.RequiredTons:F1} | {-100*w.MarginTons/w.DisplacementTons:F1}% | hull {w.HullAndFittingsTons:F1} | armor {w.ArmorTons:F1} | machinery {w.MachineryTons:F1} | fuel {w.FuelTons:F1}");
        Assert.True(errors.Average(x => Math.Abs(x.Error)) < 15);
    }
}
