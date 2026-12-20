using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace NavalCombatCore
{
    public enum DesignMachinery { Automatic, Reciprocating, SteamTurbine }

    public partial class ShipClass
    {
        public ShipWeightEstimate EstimateWeight() => new(this);
    }

    /// <summary>Design load in long tons, in catalog order. See ShipWeightModel.md.</summary>
    public sealed class ShipWeightEstimate
    {
        const double PoundsPerTon = 2240;
        public bool IsApplicable { get; }
        public double DisplacementTons { get; }
        public double HullAndFittingsTons { get; }
        public DesignMachinery Machinery { get; }
        public double MachineryTons { get; }
        public double? FuelCapacityTons { get; }
        public double FuelTons { get; }
        public double ArmorTons { get; }
        public IReadOnlyList<BatteryWeight> Batteries { get; } = Array.Empty<BatteryWeight>();
        public double GunMountsTons { get; }
        public double GunAmmunitionTons { get; }
        public double RapidFireTons { get; }
        public double TorpedoLaunchersTons { get; }
        public double TorpedoesTons { get; }
        public double MiscellaneousTons { get; }

        public double RequiredTons => HullAndFittingsTons + MachineryTons + FuelTons + ArmorTons
            + GunMountsTons + GunAmmunitionTons + RapidFireTons
            + TorpedoLaunchersTons + TorpedoesTons + MiscellaneousTons;
        public double MarginTons => DisplacementTons - RequiredTons;
        public bool IsOverweight => IsApplicable && MarginTons < 0;

        internal ShipWeightEstimate(ShipClass ship)
        {
            IsApplicable = ship.type != ShipType.LandBattery;
            if (!IsApplicable) return;

            DisplacementTons = Positive(ship.displacementTons);
            var year = ship.referenceYear > 0 ? ship.referenceYear : 1900;
            var length = Positive(ship.lengthFoot);
            var beam = Positive(ship.beamFoot);
            var draft = Positive(ship.draftFoot);
            if (DisplacementTons > 0)
            {
                if (length == 0) length = ShipClass.CalculateLengthFootFromDisplacementAndType(DisplacementTons, ship.type);
                if (beam == 0) beam = ShipClass.CalculateBeamFootFromDisplacementAndType(DisplacementTons, ship.type);
                if (draft == 0) draft = ShipClass.CalculateDraftFootFromDisplacementAndType(DisplacementTons, ship.type);
            }

            // At fixed dimensions the entered displacement is only the budget, never a target to fit.
            var p = Profile(ship.type, ship.extraShipType, year, length, beam);
            bool small = ship.type is ShipType.Destroyer or ShipType.TorpedoBoat;
            double draftShare = small ? .25 : .5;
            double depth = draftShare * draft + (1 - draftShare) * beam / p.BeamDraft;
            double size = length * beam * depth * p.Fullness / 35;
            HullAndFittingsTons = size * p.Hull;

            Machinery = ResolveMachinery(ship, year);
            double speed = Positive(ship.speedKnots);
            double power = Math.Pow(size, 2d / 3) * Math.Pow(speed, 3) / p.Admiralty;
            double specificPower = p.PowerPerTon * (1 + .014 * Math.Clamp(year - 1905, -30, 15));
            if (Machinery == DesignMachinery.SteamTurbine) specificPower *= 1.28;
            if (small && size > 0)
            {
                // Lightweight plants in fast small craft. Keep demand increasing with speed.
                double scale = ship.type == ShipType.Destroyer ? 9.6 : 9;
                specificPower *= Math.Pow(Math.Max(.9, speed / (scale * Math.Pow(size, 1d / 6))), 2);
            }
            MachineryTons = power / specificPower;

            // The logs give bunker capacity. A lone zero with the other fuel unknown is inconclusive.
            var capacity = Positive(ship.coalTons ?? 0) + Positive(ship.oilTons ?? 0);
            if (capacity > 0 || (ship.coalTons.HasValue && ship.oilTons.HasValue))
                FuelCapacityTons = capacity;
            FuelTons = ship.authoring?.fuelLoadTons is double load ? Positive(load)
                : Math.Min(size * p.Fuel, FuelCapacityTons ?? double.MaxValue);
            ArmorTons = Armor(ship, length, beam, draft);
            Batteries = ship.batteryRecords.Select(b => new BatteryWeight(b)).ToArray();
            GunMountsTons = Batteries.Sum(b => b.MountsTons);
            GunAmmunitionTons = Batteries.Sum(b => b.AmmunitionTons);
            // Entries after level zero describe damage states, not additional installations.
            RapidFireTons = ship.rapidFireBatteryRecords.Sum(r =>
                (Positive(r.barrelsLevelPort.FirstOrDefault()) + Positive(r.barrelsLevelStarboard.FirstOrDefault()))
                * 1.6 * Math.Pow(Positive(r.GetShellSizeInch()) / RapidFireBatteryRecord.defaultShellSizeInch, 3));
            TorpedoLaunchersTons = ship.torpedoSector.mountLocationRecords.Sum(m =>
                Positive(m.barrels) * (m.torpedoMounting == TorpedoMounting.Trainable ? 2 : 1));
            TorpedoesTons = Positive(ship.torpedoSector.ammunitionCapacity) * ShipClass.torpedoWeightPounds / PoundsPerTon;
            // Auxiliary ship logs have no separate cargo or workshop allowance.
            bool auxiliary = ship.type is ShipType.Transport or ShipType.ArmedMerchantCruiser or ShipType.Repair;
            MiscellaneousTons = (.04 + (auxiliary ? .20 : 0)) * size + .22 * Positive(ship.complementMen);
        }

        static double Positive(double value) => double.IsFinite(value) && value > 0 ? value : 0;

        static (double Fullness, double BeamDraft, double Hull, double Fuel, double Admiralty, double PowerPerTon)
            Profile(ShipType type, ExtraShipType extra, int year, double length, double beam) => type switch
        {
            ShipType.Battleship when extra is ExtraShipType.Ironclad or ExtraShipType.Predreatought
                || (year < 1906 && extra != ExtraShipType.Dreadnought) => (.625, 2.95, .385, .05, 275, 9.5),
            ShipType.Battleship => (.565, 2.95, .34, .05, 275, 9.5),
            ShipType.Battlecruiser => (.53, 3.15, .385, .055, 250, 10.5),
            ShipType.ArmoredCruiser => (.49, 2.7, .41, .08, 235, 10.5),
            ShipType.Destroyer => (.30 + .20 * Math.Clamp((year - 1903) / 9d, 0, 1), 2.7, .43, .11, 155, 38),
            ShipType.TorpedoBoat => (.35, 3, .39, .095, 155, 42),
            ShipType.PatrolGunboat when length > 8 * beam && beam < 30 => (.32, 2.65, .47, .095, 185, 28),
            ShipType.PatrolGunboat => (.46, 2.65, .53, .095, 185, 11),
            ShipType.Transport or ShipType.ArmedMerchantCruiser => (.27, 1.5, .52, .10, 240, 9),
            ShipType.Repair => (.66, 3.2, .56, .10, 240, 9),
            _ => (.50, 2.55, extra == ExtraShipType.UnprotectedCruiser ? .56 : .44, .09, 225, 13)
        };

        static DesignMachinery ResolveMachinery(ShipClass ship, int year)
        {
            var choice = ship.authoring?.machinery ?? DesignMachinery.Automatic;
            if (choice != DesignMachinery.Automatic) return choice;
            var description = ship.engineDesc?.english ?? "";
            bool Matches(string pattern) => Regex.IsMatch(description, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (Matches(@"turbine|Parsons|Curtis|\b(GT|DT|IRGT)\b"))
                return DesignMachinery.SteamTurbine;
            if (Matches(@"expansion|reciprocating|compound|\b(VTE|HTE|VITE|TE|VQE|VDE|RC|HC|VC|HCR|CR)\b"))
                return DesignMachinery.Reciprocating;
            return year >= 1906 ? DesignMachinery.SteamTurbine : DesignMachinery.Reciprocating;
        }

        static double Armor(ShipClass ship, double length, double beam, double draft)
        {
            // Equivalent plate areas. Turret and barbette plating is counted here only.
            var a = ship.armorRating;
            static double Thickness(ArmorRatingReocrd record) => Positive(record.actualInch);
            double deck = ship.extraShipType == ExtraShipType.ProtectedCruiser ? .30 : .46;
            var tops = deck * Thickness(a.deck) + .07 * Thickness(a.superStructureHorizontal)
                + .08 * Thickness(a.superStructureVertical) + .022 * Thickness(a.conningTower)
                + .05 * Thickness(a.turretHorizontal) + .06 * Thickness(a.turretVertical)
                + .09 * Thickness(a.barbette);
            var sides = .245 * Thickness(a.mainBelt) + .115 * Thickness(a.beltEnd);
            return .0182 * length * (beam * tops + 2 * draft * sides);
        }

        public sealed class BatteryWeight
        {
            public IReadOnlyList<(double MountTons, double AmmunitionTons)> Mounts { get; }
            public double MountsTons { get; }
            public double AmmunitionTons { get; }

            internal BatteryWeight(BatteryRecord battery)
            {
                // Capacity is for the whole battery, even during editing with no mounts yet.
                AmmunitionTons = Positive(battery.ammunitionCapacity) * Positive(battery.shellWeightPounds)
                    * 1.4 / PoundsPerTon;
                double barrels = battery.mountLocationRecords.Sum(m => Positive(m.barrels));
                double unit = 30 * Math.Pow(Positive(battery.shellSizeInch) / 6, 3);
                Mounts = battery.mountLocationRecords.Select(m =>
                {
                    double factor = m.gunMounting switch { GunMounting.Fixed => .5, GunMounting.Casemate => .6, _ => 1 };
                    var count = Positive(m.barrels);
                    return (unit * factor * count, barrels > 0 ? AmmunitionTons * count / barrels : 0);
                }).ToArray();
                MountsTons = Mounts.Sum(m => m.MountTons);
            }
        }
    }
}
