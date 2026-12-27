using System.Collections.Generic;
using System;
using System.Linq;
using System.Xml.Serialization;

namespace NavalCombatCore
{
    public enum AppearanceReviewStatus { Procedural, Unreviewed, Reviewed }

    public partial class ShipClass
    {
        public DateTime? appearanceReviewedAtUtc;
        public bool ShouldSerializeappearanceReviewedAtUtc() => appearanceReviewedAtUtc.HasValue;
        public ShipGraphicParameters AutomaticHull() =>
            ShipGraphicLayoutBuilder.AutomaticHull(Enum.TryParse<PlaceholderShipType>(type.ToString(), out var t)
                ? t : PlaceholderShipType.NotSpecified, beamFoot);

        public bool HasGraphicOverrides()
        {
            var g = graphicParameters;
            if (g == null) return false;
            if (g.layoutTemplate != ShipLayoutTemplate.Automatic || g.replaceStructures ||
                g.structures.Count > 0 || g.mounts.Count > 0 || g.customObserver ||
                !string.IsNullOrEmpty(g.mainBridgeId) || g.hullHalfOutline != null || g.insetDeckHalfOutline != null ||
                g.bowFullness != 1 || g.sternFullness != .65 || g.stemProjection != 0 || g.sternProjection != 0 ||
                g.waterlineToDeckBeam != ShipGraphicLayoutBuilder.HullBottomBeamScale) return true;
            var defaults = AutomaticHull();
            return g.hullDeckMaterial != defaults.hullDeckMaterial || g.addHullRails != defaults.addHullRails ||
                Math.Abs(g.freeboard - defaults.freeboard) > .000001;
        }

        [XmlIgnore]
        public AppearanceReviewStatus AppearanceStatus =>
            HasGraphicOverrides() || torpedoSector?.mountLocationRecords?.Any(t => t.torpedoGraphic?.HasOverrides == true) == true
                ? appearanceReviewedAtUtc.HasValue ? AppearanceReviewStatus.Reviewed : AppearanceReviewStatus.Unreviewed
                : AppearanceReviewStatus.Procedural;

        public ShipClassAuthoring authoring;
        public bool ShouldSerializeauthoring() => authoring != null;
    }

    public sealed class ShipClassAuthoring
    {
        public int version = 1;
        public List<string> automaticFields = new();
        public List<MountPair> mountPairs = new();

        // Optional design assumptions only. Leave catalog capacities and combat data intact.
        public DesignMachinery machinery;
        public double? fuelLoadTons;
        public bool ShouldSerializemachinery() => machinery != DesignMachinery.Automatic;
        public bool ShouldSerializefuelLoadTons() => fuelLoadTons.HasValue;
    }

    public sealed class MountPair
    {
        public string first, second;
    }
}
