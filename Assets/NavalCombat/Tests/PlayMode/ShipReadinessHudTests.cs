#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NavalCombat.Unity;
using NavalCombatCore;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace NavalCombat.Tests
{
public class ShipReadinessHudTests : NavalHudTestFixture
{
    [UnityTest]
    public IEnumerator PortArthurReadinessFollowsTheSelectedShipAndMinuteClock()
    {
        yield return OpenFleet("RJH - Torpedo Attack, Port Arthur.scen.xml", "Petropavlovsk");
        var state = game.Session.GameState;
        var ship = state.shipLogsOnMap.Single(s => s.objectId == game.Session.SelectedObjectId);
        var stats = rootVisualElement.Q<Label>("shipStats");
        var status = rootVisualElement.Q<Label>("shipReadiness");
        void Check(string key, int minutes)
        {
            simulate.FrameUpdate();
            Assert.That(status.text, Is.EqualTo(NavalText.Instance.Text(key, minutes)));
            Assert.That(status.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(status.worldBound.xMin, Is.GreaterThanOrEqualTo(stats.worldBound.xMax));
            Assert.That(status.worldBound.xMax, Is.LessThanOrEqualTo(status.parent.worldBound.xMax + 1));
        }

        Assert.That(ship.IsSleepUnderSurpriseAttack());
        Check("Core.Sleep ({0} min)", 30);
        yield return SavePreview("AgentPreview/ShipReadiness", "sleep");
        var enemy = state.shipLogsOnMap.First(s => !game.Session.IsPlayerSideMember(s));
        game.Select(enemy);
        simulate.FrameUpdate();
        Assert.That(status.text, Is.Empty);
        Assert.That(status.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        game.Select(ship);

        // Trigger the fleet's inherited wake-up delay at the next minute boundary.
        var clock = state.scenarioState;
        clock.dateTime = clock.dateTime.AddSeconds(59);
        ship.MarkAttackedAtCurrentMinute();
        state.Step(1);
        yield return new WaitForSecondsRealtime(.35f);
        Check("Core.Awaking ({0} min)", 30);
        clock.dateTime = clock.dateTime.AddSeconds(59);
        state.Step(1);
        yield return new WaitForSecondsRealtime(.35f);
        Check("Core.Awaking ({0} min)", 29);
        yield return SavePreview("AgentPreview/ShipReadiness", "awaking");

        ship.doctrine.GetAwakeCountdownMinutesOwner().awakeCountdownMinutes.value = 1;
        clock.dateTime = clock.dateTime.AddSeconds(59);
        state.Step(1);
        yield return new WaitForSecondsRealtime(.35f);
        Assert.That(ship.IsFullyAwakeUnderSurpriseAttack());
        simulate.FrameUpdate();
        Assert.That(status.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        yield return SavePreview("AgentPreview/ShipReadiness", "ready");

        // A sighting under fog must not disclose the enemy's private countdown.
        enemy.position = ship.position.Clone();
        enemy.doctrine.awakeCountdownMinutes.isInherited = false;
        enemy.doctrine.awakeCountdownMinutes.value = 5;
        state.SetFogOfWar(true);
        game.Select(enemy);
        Assert.That(game.Session.SelectedObjectId, Is.EqualTo(enemy.objectId));
        Assert.That(game.Session.IsContact(enemy) && enemy.IsSurpriseRestricted());
        Assert.That(status.text, Is.Empty);
    }
}
}
#endif
