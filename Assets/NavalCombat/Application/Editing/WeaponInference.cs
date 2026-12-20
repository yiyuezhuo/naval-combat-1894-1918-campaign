using NavalCombatCore;
namespace NavalCombat.Application.Editing;
// Editor helpers extracted from the Unity adaptation layer.
public static class WeaponInference
{
    public static void InferRapid(RapidFireBatteryRecord battery)
    {
        var meta = battery.metaInfo ?? throw new InvalidOperationException("Enter weapon metadata first.");
        if (meta.shellSizeInch > 0) battery.damageFactor = Math.Floor(-0.7518 + 4.9134 * meta.shellSizeInch + .5);
        else if (meta.shellWeightPounds > 0) battery.damageFactor = Math.Floor(4.1853 + 1.4080 * meta.shellWeightPounds - .04657 * meta.shellWeightPounds * meta.shellWeightPounds + .5);
        var tiers = new (double FirstMax, double SecondMax, double FirstEffective, double SecondEffective)[] { (4,3,6,5), (5,4,8,6), (7,5,11,8), (9,7,13,10), (11,8,14,11) };
        if (meta.fireControlTier is >= 1 and <= 5)
        {
            var tier = tiers[meta.fireControlTier - 1];
            battery.fireControlRecords = [new() { fireControlMaxRange = tier.FirstMax, fireControlEffectiveRange = tier.FirstEffective },
                new() { fireControlMaxRange = tier.SecondMax, fireControlEffectiveRange = tier.SecondEffective }];
        }
    }
        public static TorpedoDamageClass InferTorpedo(double warheadLb, double diameterIn, int year)
        {
            if (warheadLb <= 437.5f)
            {
                if (diameterIn <= 17.7f)
                    return year <= 1910.5f ? TorpedoDamageClass.I : TorpedoDamageClass.F;

                if (year <= 1916.5f)
                {
                    if (warheadLb <= 324.5f)
                        return diameterIn <= 19.5f ? TorpedoDamageClass.H : TorpedoDamageClass.G;

                    return TorpedoDamageClass.G;
                }

                if (warheadLb <= 287.0f)
                    return warheadLb <= 104.0f ? TorpedoDamageClass.E : TorpedoDamageClass.G;

                return diameterIn <= 18.8f ? TorpedoDamageClass.F : TorpedoDamageClass.E;
            }

            if (warheadLb <= 780.0f)
            {
                if (warheadLb <= 597.5f)
                {
                    if (warheadLb <= 538.0f)
                        return year <= 1938.0f ? TorpedoDamageClass.E : TorpedoDamageClass.B;

                    return TorpedoDamageClass.D;
                }

                return TorpedoDamageClass.C;
            }

            return year <= 1942.0f ? TorpedoDamageClass.B : TorpedoDamageClass.A;
        }


}
