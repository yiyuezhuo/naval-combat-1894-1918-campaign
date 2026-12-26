using NavalCombatCore;
using UnityEngine;

namespace NavalCombat.Unity;

// Evaluated from simulation time, including after a load, a visibility change or a
// chart LOD switch. No frame counters, coroutines or draws from the combat RNG.
internal readonly struct SinkingMotion
{
    const float DeckAwash = .60f, Plunge = .85f;
    readonly SinkingKind kind;
    readonly uint seed;
    public readonly float Progress;
    public bool Submerged => Progress >= 1;
    public bool Active => Progress > 0 && !Submerged;

    public static SinkingMotion At(ShipLog ship, DateTime time, DateTime step)
    {
        if (ship.mapState == MapState.Destroyed)
        {
            if (ship.IsLandBattery()) return default;
            // Legacy saves and losses adjudicated at battle end have no live sequence.
            var loss = ship.loss;
            return loss == null ? new SinkingMotion(1) :
                new SinkingMotion(ship, loss.kind, loss.secondsAlreadySinking, (time - loss.time).TotalSeconds);
        }
        if (ship.operationalState != ShipOperationalState.FloodingObstruction ||
            ship.PendingSinking() is not { } pending || ship.IsLandBattery()) return default;

        return new SinkingMotion(ship, pending.kind,
            pending.turnClock.elapsedSeconds + (time - step).TotalSeconds, 0);
    }

    SinkingMotion(float progress) : this() => Progress = progress;

    SinkingMotion(ShipLog ship, SinkingKind cause, double prior, double sinceLoss)
    {
        kind = cause;
        seed = 17;
        foreach (char c in ship.objectId ?? ship.namedShipObjectId ?? "")
            seed = unchecked(seed * 31 + c);
        var (low, high) = kind switch
        {
            SinkingKind.Explosion => (30, 120),
            SinkingKind.Capsize => (120, 300),
            SinkingKind.Flooding => (300, 900),
            SinkingKind.Settling => (900, 1800),
            _ => (600, 1200)
        };
        int seconds = low + (int)((seed >> 2) % (high - low + 1));
        // While still an obstruction a vessel must remain visible, even after
        // repeated failed sinking rolls. Only the final plunge waits for removal.
        // The render clock can still be in the last pre-loss tick. Advance the
        // limit only once that clock has crossed the actual loss time.
        double limit = Plunge * seconds + Math.Max(0, sinceLoss);
        Progress = Mathf.Clamp01((float)(Math.Min(prior + sinceLoss, limit) / seconds));
    }

    public (Quaternion tilt, float drop) Pose(Bounds hull, float freeboard)
    {
        float settle = Mathf.Min(Progress / DeckAwash, 1);
        float flood = Mathf.InverseLerp(DeckAwash, Plunge, Progress);
        float fall = Mathf.InverseLerp(Plunge, 1, Progress);
        float roll = kind == SinkingKind.Capsize
            ? 19 * settle + 32 * flood + 32 * fall
            : 6 * settle + 10 * flood + 13 * fall;
        float pitch = (2 * settle + 4 * flood + 3 * fall) * (kind == SinkingKind.Capsize ? .24f : 1);
        var tilt = Quaternion.Euler((seed & 1) == 0 ? pitch : -pitch, 0, (seed & 2) == 0 ? roll : -roll);
        var up = Quaternion.Inverse(tilt) * Vector3.up;
        // Keep the open lower edge of the waterline mesh below the sea as the
        // opposite end rises. Finish below even the highest tilted mast.
        float rise = Mathf.Abs(up.x) * hull.extents.x + Mathf.Abs(up.z) * hull.extents.z;
        float draft = freeboard * (.36f * settle * settle + 1.12f * flood);
        float drop = Mathf.Max(draft, rise + hull.min.y * up.y + 1);
        float clearance = rise + hull.max.y * up.y + 5;
        return (tilt, Mathf.Lerp(drop, clearance, fall * fall));
    }
}
