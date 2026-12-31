using System;
using System.Collections.Generic;
using CoreUtils;
using YYZ;

namespace NavalCombatCore
{
    public class MaskCheckResult
    {
        public bool isMasked;
        public object maskedObject;
        public string message;
    }

    public class CollideCheckResult
    {
        public ShipLog collided;
        public ArmorLocation collideLocation;
        public double impactAngleDeg;
    }

    /// <summary>First entry into a friendly hull's safety margin. Positions are relative to the shooter at launch.</summary>
    public sealed record TorpedoLaneConflict(string ShipId, double Seconds, double DistanceYards,
        double StartEastYards, double StartNorthYards, double PredictedEastYards, double PredictedNorthYards);

    // IMaskProvider should look at NavalGameState's data, such as location of ships and size, to determine if LOS is masked.
    // The object which is at src location would not block LOS.
    public interface IMaskCheckService
    {
        MaskCheckResult Check(LatLon src, LatLon dst);
        MaskCheckResult Check(ShipLog observer, ShipLog target);
        CollideCheckResult CollideCheck(IObjectIdLabeled observer, double testDistanceYards);
        TorpedoLaneConflict CheckTorpedoLane(ShipLog shooter, double azimuthDeg, double speedKnots, double distanceYards);
    }


    public class FallbackMaskChecker : IMaskCheckService
    {
        public static readonly FallbackMaskChecker Instance = new();

        public MaskCheckResult Check(LatLon src, LatLon dst) => new();
        public MaskCheckResult Check(ShipLog observer, ShipLog target) => new();
        public CollideCheckResult CollideCheck(IObjectIdLabeled observer, double testDistanceYards) => null;
        public TorpedoLaneConflict CheckTorpedoLane(ShipLog shooter, double azimuthDeg, double speedKnots, double distanceYards) => null;
    }

    public static class NavalCombatServices
    {
        public static IMaskCheckService GetMaskCheckService()
        {
            return ServiceLocator.Get<IMaskCheckService>() ?? FallbackMaskChecker.Instance;
        }
    }

}
