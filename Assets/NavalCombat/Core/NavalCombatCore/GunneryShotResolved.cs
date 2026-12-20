using System;
using System.Collections.Generic;

namespace NavalCombatCore
{
    public enum GunneryWeaponKind
    {
        Battery,
        RapidFiring
    }

    /// <summary>
    /// Immutable transient notification emitted after a gunnery round has been
    /// completely resolved. It is deliberately not part of serialized game state.
    /// </summary>
    public sealed record GunneryShotResolvedEvent(
        DateTime ResolutionTime,
        string ShooterId,
        string TargetId,
        string WeaponId,
        GunneryWeaponKind WeaponKind,
        double DistanceYards,
        double ShellDiameterInch,
        bool Hit,
        double ShooterLatitudeDeg,
        double ShooterLongitudeDeg,
        double TargetLatitudeDeg,
        double TargetLongitudeDeg)
    {
        // Rapid fire and ineffective hits have no armour/penetration roll.
        public AmmunitionType? Ammunition { get; init; }
        public ArmorLocation? Armor { get; init; }
        public HitLocationMerchantVessel? MerchantLocation { get; init; }
        public HitPenDetType? Penetration { get; init; }
        public DamageOutcome Outcome { get; init; }
    }

    public enum Catastrophe { None, Magazine, Cargo }

    // Shared by all chained damage effects of one impact. No save-game fields
    // or additional dice rolls. Consumers receive this only after resolution.
    public sealed class DamageOutcome
    {
        public Catastrophe Explosion { get; internal set; }
        public IReadOnlyList<string> Ignitions => fires;
        List<string> fires;
        internal void Ignite(SubState fire) => (fires ??= new()).Add(fire.objectId);
    }

    // Immediate shell catastrophes travel with their shell. This notification
    // covers torpedo hits, later damage ticks and independent explosions.
    public sealed record ShipBlastEvent(DateTime ResolutionTime, string TargetId, DamageOutcome Outcome,
        double? TorpedoHeadingDeg = null, double LatitudeDeg = 0, double LongitudeDeg = 0);
}
