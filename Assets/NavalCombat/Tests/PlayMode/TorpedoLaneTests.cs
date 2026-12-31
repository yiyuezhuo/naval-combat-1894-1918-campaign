#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NavalCombat.Avalonia.Resources;
using NavalCombat.Avalonia.ViewModels;
using NavalCombatCore;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace NavalCombat.Tests
{
public class TorpedoLaneTests : NavalHudTestFixture
{
    ShipLog shooter, friend, target;

    // Isolate the three hulls from other divisions while retaining the scenario's actual fittings and sides.
    LatLon Point(double east, double north) =>
        new(38 + north / MeasureUtils.YardsPerDegree, 121 + east / new MeasureUtils.LocalProjection(38, 121).lonScaleYards);

    IEnumerator OpenPort()
    {
        yield return OpenFleet("RJH - Torpedo Attack, Port Arthur.scen.xml", "Asashio");
        var ships = game.Session.GameState.shipLogsOnMap;
        shooter = ships.Single(s => s.namedShip.name.english == "Asashio");
        friend = ships.Single(s => s.namedShip.name.english == "Shirakumo");
        target = ships.Single(s => s.namedShip.name.english == "Sevastopol");
        shooter.position = Point(0, 0);
        shooter.headingDeg = 270;
        target.position = Point(0, -800);
        target.headingDeg = 90;
        target.speedKnots = 0;
    }

    TorpedoFireEvaluation Evaluate()
    {
        using var context = TorpedoAttackContext.Begin();
        var mount = shooter.torpedoSectorStatus.mountStatus[0];
        var ai = TorpedoFireEvaluation.Evaluate(shooter, target, mount, context).Single(e => e.SpeedKnots == 28);
        Assert.That(TorpedoFireEvaluation.EvaluateManual(shooter, target, mount, context)
            .Single(e => e.SpeedKnots == 28), Is.EqualTo(ai));
        return ai;
    }

    [UnityTest]
    public IEnumerator NearbyConsortAndCurrentBearingDoNotBlockAClearLead()
    {
        yield return OpenPort();
        // Port Arthur 00:40. The old 400 yd rectangle included the launch point.
        friend.position = Point(-181, -8);
        friend.headingDeg = 272.83;
        friend.speedKnots = 17.19;
        target.position = Point(-135, -796);
        Assert.That(Evaluate().CanFireManually, Is.True);

        target.position = Point(0, -800);
        target.speedKnots = 10;
        friend.speedKnots = 0;
        friend.position = Point(0, -400);
        var clear = Evaluate();
        Assert.That(clear.CanFireManually, Is.True);
        Assert.That(BearingOnlySolution.Evaluate(shooter, target.position).Conflict.ShipId, Is.EqualTo(friend.objectId));

        friend.position = Point(10 * MeasureUtils.navalMileToYard / 3600 * clear.ArrivalSeconds / 2, -400);
        var blocked = Evaluate();
        Assert.That(blocked.Conflict.ShipId, Is.EqualTo(friend.objectId));
        Assert.That(blocked.HasSolution, Is.True);
        Assert.That(blocked.Score, Is.EqualTo(clear.Score));
        Assert.That(blocked.ManualBlocks, Is.EqualTo(TorpedoFireBlock.Unsafe));
        Assert.That(BearingOnlySolution.Evaluate(shooter, target.position).Conflict, Is.Null);
    }

    [UnityTest]
    public IEnumerator ChecksOnlyToInterceptAndReportsFirstHullRegardlessOfListOrder()
    {
        yield return OpenPort();
        friend.position = Point(0, -890);
        friend.headingDeg = 90;
        friend.speedKnots = 0;
        Assert.That(Evaluate().Conflict, Is.Null);
        friend.position = Point(25, -400);
        Assert.That(Evaluate().Conflict, Is.Not.Null);
        friend.headingDeg = 180;
        Assert.That(Evaluate().Conflict, Is.Null);

        var other = game.Session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == "Kasumi");
        other.speedKnots = 0;
        friend.position = Point(0, -200);
        other.position = Point(0, -600);
        Assert.That(Evaluate().Conflict.ShipId, Is.EqualTo(friend.objectId));
        (friend.position, other.position) = (other.position, friend.position);
        Assert.That(Evaluate().Conflict.ShipId, Is.EqualTo(other.objectId));
        target.position = Point(0, -1300);
        Assert.That(Evaluate().ManualBlocks, Is.EqualTo(TorpedoFireBlock.Range));
    }

    [UnityTest]
    public IEnumerator CrossingDependsOnSpeedAndUpdatesLaunchControls()
    {
        yield return OpenPort();
        friend.position = Point(-400 * 24d / 28, -400);
        friend.headingDeg = 90;
        friend.speedKnots = 24;
        var mount = shooter.torpedoSectorStatus.mountStatus[0];
        var bol = BearingOnlySolution.Evaluate(shooter, target.position);
        Assert.That(bol.Conflict.ShipId, Is.EqualTo(friend.objectId));
        Assert.That(bol.Tubes.Any(t => t.CanFire), Is.False);
        Assert.Throws<System.InvalidOperationException>(() => BearingOnlySolution.Launch(shooter, target.position, 0, 0));
        Assert.Throws<System.InvalidOperationException>(() => TorpedoFireEvaluation.LaunchManual(shooter, target, mount.objectId, 28, 1000));

        game.OpenTorpedoAnalysis(shooter, target);
        yield return null;
        var settings = rootVisualElement.Q<PopupField<TorpedoMountOption>>("torpedoSetting");
        var fire = rootVisualElement.Q<Button>("torpedoFire");
        var name = rootVisualElement.Q<Label>(className: "lane-blocker");
        var status = rootVisualElement.Q<Label>("torpedoManual");
        settings.value = settings.choices.First(o => o.Evaluation.SpeedKnots == 28);
        yield return null;
        var fast = settings.value.Evaluation;
        Assert.That(fast.Conflict.Seconds, Is.InRange(24d, 26d));
        Assert.That(fast.Conflict.DistanceYards, Is.InRange(390d, 400d));
        Assert.That(fast.CanFire, Is.False);
        Assert.That(fire.enabledSelf, Is.False);
        Assert.That(status.text, Does.Contain(NavalDisplayNames.Ship(friend)));
        Assert.That(name.text, Is.EqualTo(NavalDisplayNames.Ship(friend)));
        Assert.That(name.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        yield return new WaitForSecondsRealtime(.3f);
        yield return SavePreview("AgentPreview/TorpedoLane", "crossing");

        settings.value = settings.choices.First(o => o.Evaluation.SpeedKnots == 24);
        yield return null;
        Assert.That(settings.value.Evaluation.Conflict, Is.Null);
        Assert.That(settings.value.Evaluation.CanFire, Is.True);
        Assert.That(fire.enabledSelf, Is.True);
        Assert.That(status.text, Does.Not.Contain(NavalDisplayNames.Ship(friend)));
        Assert.That(name.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        yield return new WaitForSecondsRealtime(.3f);
        yield return SavePreview("AgentPreview/TorpedoLane", "clear");

        // A friendly currently across the line clears it well before the torpedo arrives.
        friend.position = Point(0, -400);
        Assert.That(Evaluate().CanFireManually, Is.True);
        TorpedoFireEvaluation.LaunchManual(shooter, target, mount.objectId, 28, 1000);
        Assert.That(game.Session.GameState.launchedTorpedos.Single().speedKnots, Is.EqualTo(28));
    }
}
}
#endif
