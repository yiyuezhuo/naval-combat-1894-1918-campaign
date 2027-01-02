#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NavalCombat.Application;
using NavalCombat.Unity;
using NavalCombatCore;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace NavalCombat.Tests
{
public class FogOfWarHudTests : NavalHudTestFixture
{
    [UnityTest]
    public IEnumerator ScenarioChoiceCarriesThroughFleetSetup()
    {
        yield return OpenArchive();
        var root = rootVisualElement;
        var fog = root.Q<Toggle>("scenarioFogOfWar");
        var settings = root.Q<Button>("archiveSettings");
        yield return new WaitUntil(() => root.Q<Button>("load").enabledSelf);
        yield return null;
        Assert.That(fog.parent, Is.SameAs(settings.parent));
        Assert.That(fog.worldBound.width, Is.GreaterThan(0));
        Assert.That(fog.worldBound.xMin, Is.GreaterThanOrEqualTo(settings.worldBound.xMax));
        Assert.That(fog.worldBound.center.y, Is.EqualTo(settings.worldBound.center.y).Within(1));
        const string key = "Naval.FogOfWar";
        var hadPreference = PlayerPrefs.HasKey(key);
        var saved = PlayerPrefs.GetInt(key, 1);
        Assert.That(fog.value, Is.EqualTo(saved != 0));
        yield return SavePreview("AgentPreview/ScenarioFog", "selection");
        try
        {
            simulate.Click(fog);
            yield return null;
            Assert.That(fog.value, Is.EqualTo(saved == 0));
            Assert.That(PlayerPrefs.GetInt(key), Is.EqualTo(fog.value ? 1 : 0));
            simulate.Click(settings);
            yield return null;
            Assert.That(root.Q<Toggle>("settingsFogOfWar").value, Is.EqualTo(fog.value));

            var loading = game.OpenScenarioAsync(BattleSession.DefaultScenarioId);
            yield return new WaitUntil(() => loading.IsCompleted);
            loading.GetAwaiter().GetResult();
            yield return null;
            simulate.Click(root.Q<Button>("fleetTurns"));
            yield return null;
            Assert.That(root.Q("turnFog"), Is.Null);
            yield return SavePreview("AgentPreview/ScenarioFog", "fleet-setup");
            simulate.Click(root.Q<Button>("startFleetTurns"));
            yield return null;
            Assert.That(game.Session.UsesFleetTurns);
            Assert.That(game.Session.GameState.FogOfWarEnabled, Is.EqualTo(fog.value));
        }
        finally
        {
            if (hadPreference) PlayerPrefs.SetInt(key, saved);
            else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
    }

    [UnityTest]
    public IEnumerator FinalSituationRevealsHiddenShipsAndExpandsSelectedContact()
    {
        yield return OpenFleet("RJH - Torpedo Attack, Port Arthur.scen.xml", "Asashio", fogOfWar: true);
        var session = game.Session;
        var state = session.GameState;
        var fleet = state.shipLogsOnMap.Where(session.IsPlayerSideMember).ToList();
        var enemies = state.shipLogsOnMap.Where(s => !session.IsPlayerSideMember(s)).ToList();
        var contact = enemies[0];
        var hidden = enemies[1];
        contact.position = fleet[0].position.Clone();
        hidden.position = new LatLon(38, 130);
        state.RefreshVisualContacts();
        game.Select(contact);
        yield return null;
        Assert.That(session.IsContact(contact));
        Assert.That(session.CanDisplay(hidden), Is.False);
        Assert.That(rootVisualElement.Q("contactPanel").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));

        var historyCount = state.contactHistory.Count;
        Assert.That(session.ConcludeBattle("End of test"));
        yield return null;
        yield return null;
        var final = NavalText.Instance.Text("Ui.Shell.ViewFinalSituation");
        simulate.Click(rootVisualElement.Q("modalActions").Query<Button>().ToList().Single(b => b.text == final));
        yield return null;

        Assert.That(session.HasPlayerFog, Is.False);
        Assert.That(session.CanDisplay(hidden) && session.CanInspect(hidden));
        Assert.That(session.SelectedObjectId, Is.EqualTo(contact.objectId));
        Assert.That(rootVisualElement.Q("contactPanel").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        Assert.That(rootVisualElement.Q("inspector").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(rootVisualElement.Q("maneuverOrders").enabledInHierarchy, Is.False);
        Assert.That(state.FogOfWarEnabled);
        Assert.That(state.contactHistory.Count, Is.EqualTo(historyCount));
    }
}
}
#endif
