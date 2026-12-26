using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class SunlightTests
{
    [Theory]
    [InlineData(0, DayNightLevel.Day)]
    [InlineData(-0.832, DayNightLevel.Day)]
    [InlineData(-0.833, DayNightLevel.Twilight)]
    [InlineData(-6, DayNightLevel.Twilight)]
    [InlineData(-11.999, DayNightLevel.Twilight)]
    [InlineData(-12, DayNightLevel.Night)]
    [InlineData(-18, DayNightLevel.Night)]
    public void HorizonModifiersApplyOnlyDuringZ5Twilight(double altitude, DayNightLevel expected)
    {
        var sun = new SunState { altitudeDeg = altitude, azimuthDeg = 270 };
        Assert.Equal(expected, sun.GetDayNightLevel());
        bool twilight = expected == DayNightLevel.Twilight;
        Assert.Equal(twilight ? 1 : 0, NavalUtils.GetDawnDuskFireControlOffset(sun, 270));
        Assert.Equal(twilight ? -2 : 0, NavalUtils.GetDawnDuskFireControlOffset(sun, 90));
        Assert.Equal(0, NavalUtils.GetDawnDuskFireControlOffset(sun, 180));
    }
}
