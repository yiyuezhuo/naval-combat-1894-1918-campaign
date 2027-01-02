#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NavalCombat.Unity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace NavalCombat.Tests
{
public class TutorialNavigationTests : NavalHudTestFixture
{
    static readonly string[] Tutorials = { NavalGame.TutorialScenario, NavalGame.MediumTutorialScenario };

    [UnityTest]
    public IEnumerator TutorialReportReopensTutorialPicker([ValueSource(nameof(Tutorials))] string scenario)
    {
        MenuNavigation.Open(MenuNavigation.Scenarios, scenario: scenario);
        yield return null;
        game = Object.FindAnyObjectByType<NavalGame>();
        yield return new WaitUntil(() => game.Ready);
        SetUIContent(game.GetComponent<UIDocument>());
        Assert.That(game.Session.CurrentScenarioId, Is.EqualTo(scenario));
        Assert.That(game.Session.ConcludeBattle("End of test"));
        yield return null;
        yield return null;

        var back = rootVisualElement.Q("modalActions").Q<Button>("returnToTutorial");
        Assert.That(back, Is.Not.Null);
        if (NavalText.Instance.Culture == "en") Assert.That(back.text, Is.EqualTo("Return to tutorial"));
        simulate.Click(back);
        SetUIContent(null);
        yield return null;
        yield return null;

        var menu = SceneManager.GetActiveScene();
        Assert.That(menu.name, Is.EqualTo("MainMenu"));
        var root = menu.GetRootGameObjects().Select(o => o.GetComponent<UIDocument>()).Single(d => d != null).rootVisualElement;
        Assert.That(root.Q("tutorialBackdrop").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Assert.That(root.Q("commands").enabledSelf, Is.False);
        Assert.That(MenuNavigation.TakeTutorialRequest(), Is.False);
    }

    [UnityTest]
    public IEnumerator NormalReportStillReturnsToScenarioSelection()
    {
        yield return OpenFleet("RJH - Torpedo Attack, Port Arthur.scen.xml", "Asashio");
        Assert.That(game.Session.ConcludeBattle("End of test"));
        yield return null;
        yield return null;
        var actions = rootVisualElement.Q("modalActions");
        Assert.That(actions.Q("returnToTutorial"), Is.Null);
        var label = NavalText.Instance.Text("Ui.Pause.Scenarios");
        simulate.Click(actions.Query<Button>().ToList().Single(b => b.text == label));
        yield return null;
        Assert.That(game.CurrentScreen, Is.EqualTo("archive"));
    }
}
}
#endif
