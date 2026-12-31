#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NavalCombat.Application;
using NavalCombat.Avalonia.Resources;
using NavalCombat.Unity;
using NavalCombatCore;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;

namespace NavalCombat.Tests
{

public class DivisionOrderHudTests : RuntimeUITestFixture
{
    const string Preview = "AgentPreview/CompactDivision";
    NavalGame game;

    IEnumerator Capture(string state)
    {
        for (int i = 0; i < 3; i++) yield return null;
        var section = rootVisualElement.Q("divisionPanel");
        Assert.That(section.worldBound.width, Is.GreaterThan(150));
        foreach (var button in section.Query<Button>().ToList())
            if (button.worldBound.width > 0)
                Assert.That(button.worldBound.xMax, Is.LessThanOrEqualTo(section.worldBound.xMax + 1), button.name);
        if (!Directory.Exists(Preview) || UnityEngine.Application.isBatchMode) yield break;
        yield return new WaitForEndOfFrame();
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes($"{Preview}/{state}.png", image.EncodeToPNG());
        Object.Destroy(image);
    }

    IEnumerator OpenFleet(string scenario, string flagship, BattleParticipationMode participation = BattleParticipationMode.FleetCommand)
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/NavalCombat/Scenes/NavalCombat.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        game = Object.FindAnyObjectByType<NavalGame>();
        yield return new WaitUntil(() => game.Ready);
        SetUIContent(game.GetComponent<UIDocument>());
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        void CloseDialogs() => typeof(NavalGame).GetMethod("ClearDialogs", flags).Invoke(game, new object[] { false });
        CloseDialogs();
        var loading = game.OpenScenarioAsync(scenario);
        yield return new WaitUntil(() => loading.IsCompleted);
        loading.GetAwaiter().GetResult();
        var session = game.Session;
        var lead = session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == flagship);
        typeof(NavalGame).GetField("selectedPost", flags).SetValue(game,
            session.RootGroups.Single(g => g.objectId == session.GetSideId(lead)));
        typeof(NavalGame).GetField("fogOfWar", flags).SetValue(game, false);
        game.StartParticipation(participation);
        session.SetSimulationSpeed(SimulationSpeed.Paused);
        CloseDialogs();
        game.Select(lead);
        yield return null;
    }

    [UnityTest]
    public IEnumerator PortArthurManualOverrideAndResume()
    {
        yield return OpenFleet("RJH - Torpedo Attack, Port Arthur.scen.xml", "Usugumo");
        var root = rootVisualElement;
        var lead = game.Session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == "Usugumo");
        var ai = root.Q<Toggle>("divisionAi");
        var plan = lead.torpedoManeuver;
        var state = root.Q<Label>("divisionState");
        yield return Capture("port-start");
        Assert.That(ai.value && lead.UsesAutomaticManeuver());
        Assert.That(plan.mission, Is.EqualTo(TorpedoMission.IndependentAttack));
        Assert.That(plan.mode, Is.Not.EqualTo(TorpedoManeuver.Screen));
        Assert.That(root.Q("pinWaypoint1"), Is.Not.Null);
        Assert.That(ai.worldBound.xMin, Is.GreaterThanOrEqualTo(root.Q("screenTarget").worldBound.xMax));
        Assert.That(root.Q("divisionDetails").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        Assert.That(root.Q<Button>("screenTarget").text, Does.Contain("1/1"));
        Assert.That(root.Q("divisionPanel").worldBound.height, Is.LessThan(115));

        var aiPosition = ai.worldBound.center;
        root.Q<Slider>("headingSlider").value = 125;
        yield return Capture("port-manual");
        Assert.That(ai.value || lead.UsesAutomaticManeuver(), Is.False);
        Assert.That(Mathf.Abs(aiPosition.x - ai.worldBound.center.x), Is.LessThan(20));
        Assert.That(lead.desiredHeadingDeg, Is.EqualTo(125).Within(.1));
        Assert.That(state.text, Is.EqualTo(NavalCombatStrings.EnumLabel(AutomaticType.Manual)));
        Assert.That(root.Q("divisionPanel").worldBound.height, Is.LessThan(60));
        Assert.That(root.Q("issueTorpedoAttack").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        Assert.That(root.Q("pinWaypoint1"), Is.Not.Null);
        Assert.That(lead.pausedTorpedoManeuver, Is.SameAs(plan));
        var pin = root.Q("pinWaypoint1");
        var before = plan.missionRoute.Single().Clone();
        simulate.DragAndDrop(pin.worldBound.center, pin.worldBound.center + new Vector2(-50, 10));
        yield return null;
        Assert.That(MeasureUtils.ApproximateDistanceYards(before, plan.missionRoute.Single()), Is.GreaterThan(10));
        Assert.That(ai.value || lead.UsesAutomaticManeuver(), Is.False);
        Assert.That(lead.desiredHeadingDeg, Is.EqualTo(125).Within(.1));
        simulate.Click(ai);
        yield return null;
        Assert.That(lead.torpedoManeuver, Is.SameAs(plan));
        Assert.That(lead.UsesAutomaticManeuver());
        Assert.That(lead.desiredHeadingDeg, Is.Not.EqualTo(125));
        simulate.Click(ai);
        yield return null;
        Assert.That(lead.UsesAutomaticManeuver(), Is.False);
        Assert.That(lead.pausedTorpedoManeuver, Is.SameAs(plan));
        simulate.Click(ai);
        yield return null;
        root.Q<Slider>("speedSlider").value = 8;
        yield return null;
        Assert.That(ai.value, Is.False);
        Assert.That(lead.desiredSpeedKnots, Is.EqualTo(8).Within(.1));
        var language = root.Q<DropdownField>("language");
        int original = language.index;
        try
        {
            language.index = 2;
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture("port-manual-zh");
            Assert.That(root.Q<Label>("divisionState").text, Is.EqualTo("手动"));
            simulate.Click(root.Q<Toggle>("divisionAi"));
            yield return Capture("port-resume-zh");
            Assert.That(lead.torpedoManeuver, Is.SameAs(plan));
            Assert.That(lead.UsesAutomaticManeuver());
            Assert.That(lead.desiredSpeedKnots, Is.GreaterThan(8));
        }
        finally { language.index = original; }
    }

    [UnityTest]
    public IEnumerator ObserverCanInspectRaidsButCannotMoveTheirPins()
    {
        yield return OpenFleet("RJH - Torpedo Attack, Port Arthur.scen.xml", "Shirakumo", BattleParticipationMode.Observer);
        var root = rootVisualElement;
        var lead = game.Session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == "Shirakumo");
        var plan = lead.torpedoManeuver;
        yield return Capture("port-observer");
        Assert.That(plan.playerDirected, Is.False);
        Assert.That(plan.mode, Is.EqualTo(TorpedoManeuver.PrepareAttack));
        Assert.That(root.Q<Label>("divisionSummary").text, Does.Contain("1/1"));
        Assert.That(root.Q<Label>("divisionAttackTarget").text, Is.Not.Empty);
        foreach (var id in new[] { "divisionAi", "screenTarget", "divisionDetails" })
            Assert.That(root.Q(id).resolvedStyle.display, Is.EqualTo(DisplayStyle.None), id);
        Assert.That(root.Q("divisionOrders").parent.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        var pin = root.Q("pinWaypoint1");
        var before = plan.missionRoute.Single().Clone();
        simulate.DragAndDrop(pin.worldBound.center, pin.worldBound.center + new Vector2(-50, 10));
        yield return null;
        Assert.That(MeasureUtils.ApproximateDistanceYards(before, plan.missionRoute.Single()), Is.LessThan(.01));
        Assert.That(root.Q("raidNotice").ClassListContains("hidden"));
    }

    [UnityTest]
    public IEnumerator ScreenAndRaidOrders()
    {
        yield return OpenFleet("RJS - Tsushima Destroyer Test.scen.xml", "Harusame");
        var session = game.Session;
        var ships = session.GameState.shipLogsOnMap.ToDictionary(s => s.namedShip.name.english);
        var dd = ships["Harusame"];
        var bb = ships["Mikasa"];
        var root = rootVisualElement;
        Assert.That(root.Q<Toggle>("divisionAi").value, Is.False);
        var inspector = root.Q<ScrollView>("inspector");
        void Click(string id)
        {
            var button = root.Q<Button>(id);
            Assert.That(button.enabledInHierarchy, Is.True, id);
            inspector.ScrollTo(button);
            simulate.FrameUpdate();
            simulate.Click(button);
            simulate.FrameUpdate();
        }
        IEnumerator Choose(string id, string choice)
        {
            Click(id);
            yield return null;
            simulate.FrameUpdate();
            var label = root.panel.visualTree.Query<Label>().ToList()
                .LastOrDefault(item => item.text == choice && item.worldBound.width > 0);
            Assert.That(label, Is.Not.Null, id + " / " + choice);
            simulate.Click(label);
            yield return null;
        }
        yield return new WaitForSecondsRealtime(.35f);
        dd.headingDeg = 198;
        dd.speedKnots = 14.6;
        game.Select(bb);
        game.Select(dd);
        yield return Capture("manual");
        var course = root.Q<Label>("currentManeuver");
        Assert.That(course.text, Is.EqualTo(game.CurrentManeuverSummary));
        Assert.That(course.worldBound.height, Is.InRange(10f, 23f), course.text);
        Assert.That(root.Q("divisionPanel").worldBound.height, Is.LessThan(60));
        Click("divisionOrders");
        yield return null;
        yield return Choose("divisionMission", NavalCombatStrings.EnumLabel(TorpedoMission.Screen));
        Assert.That(dd.torpedoManeuver.mission, Is.EqualTo(TorpedoMission.Screen));
        yield return Choose("screenTarget", bb.GetMemberName());
        Assert.That(dd.automaticScreenGroupId, Is.Null);
        yield return Choose("standingOrder", NavalCombatStrings.Text("Ui.Shell.HoldScreen"));
        Assert.That(dd.torpedoManeuver.standingOrder, Is.EqualTo(TorpedoManeuverOrder.Screen));
        Assert.That(dd.screenTarget, Is.SameAs(bb));
        yield return Capture("screen");
        yield return Choose("standingOrder", NavalCombatStrings.EnumLabel(TorpedoManeuverOrder.PrepareAttack));
        Assert.That(dd.torpedoManeuver.standingOrder, Is.EqualTo(TorpedoManeuverOrder.PrepareAttack));
        yield return Choose("screenTarget", NavalCombatStrings.Text("Ui.Shell.AutoGuard"));
        Assert.That(dd.automaticScreenGroupId, Is.Not.Null);
        Assert.That(dd.UsesAutomaticManeuver(), Is.True);
        Assert.That(dd.torpedoManeuver.standingOrder, Is.EqualTo(TorpedoManeuverOrder.PrepareAttack));

        Assert.That(root.Q<Button>("screenTarget").text, Does.Contain(dd.screenTarget.GetMemberName()));
        yield return Capture("screen-score");
        Assert.That(root.Q<Label>("divisionScore").text, Does.Contain("/ 70"));
        Click("divisionOrders");
        yield return Capture("screen-compact");
        Assert.That(root.Q("divisionPanel").worldBound.height, Is.LessThan(115));
        Assert.That(root.Q("divisionDetails").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        game.Select(bb);
        game.Select(dd);
        yield return null;
        Assert.That(root.Q("divisionDetails").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

        Click("issueTorpedoAttack");
        yield return null;
        Assert.That(dd.torpedoManeuver.order, Is.EqualTo(TorpedoManeuverOrder.TorpedoAttack));
        Click("issueBreakAway");
        yield return null;
        Assert.That(dd.torpedoManeuver.mode, Is.EqualTo(TorpedoManeuver.BreakAway));

        game.World.SetMode("Chart");
        game.World.Fit();
        yield return null;
        var map = root.Q("viewport").worldBound;
        Vector2 At(float x, float y) => new(map.xMin + x * map.width, map.yMin + y * map.height);
        LatLon Sea(float x, float y)
        {
            Assert.That(game.World.SeaPoint(new Vector2(Screen.width * x, Screen.height * (1-y)), out var p));
            return p;
        }
        game.ShowPointMenu(Sea(.36f, .38f), At(.22f, .24f));
        yield return null;
        yield return Capture("point-menu");
        simulate.Click(root.Q<Button>("contextRaidObjective"));
        yield return null;
        var state = dd.torpedoManeuver;
        Assert.That(state.mission, Is.EqualTo(TorpedoMission.IndependentAttack));
        Assert.That(dd.screenTarget, Is.Null);
        Assert.That(state.objectivePosition, Is.Not.Null);
        yield return Capture("objective");
        Assert.That(root.Q("divisionDetails").resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
        Click("addWaypoint");
        Assert.That(root.Q("raidNotice").ClassListContains("hidden"), Is.False, "Waypoint placement starts");
        yield return Capture("placing");
        simulate.Click(At(.49f, .59f));
        yield return null;
        Assert.That(state.missionRoute, Has.Count.EqualTo(1));
        Click("setRally");
        simulate.Click(At(.26f, .62f));
        Click("setExit");
        simulate.Click(At(.18f, .44f));
        yield return null;
        Assert.That(state.rallyPosition, Is.Not.Null);
        Assert.That(state.withdrawalPoint, Is.Not.Null);
        var old = state.missionRoute[0].Clone();
        var pin = root.Q("pinWaypoint1");
        simulate.Click(pin.worldBound.center + Vector2.right * 5);
        Assert.That(MeasureUtils.ApproximateDistanceYards(old, state.missionRoute[0]), Is.LessThan(.01));
        simulate.DragAndDrop(pin.worldBound.center, At(.53f, .46f));
        yield return null;
        Assert.That(MeasureUtils.ApproximateDistanceYards(old, state.missionRoute[0]), Is.GreaterThan(10));
        Assert.That(state.missionRoute, Has.Count.EqualTo(1));
        inspector.ScrollTo(root.Q("clearRaidPoints"));
        yield return Capture("raid");
        var mission = root.Q<Button>("divisionMission");
        var captionColor = mission.parent.Q<Label>().resolvedStyle.color;
        foreach (var id in new[] { "setObjective", "setWaypoint1", "setRally", "setExit" })
        {
            var point = root.Q<Button>(id);
            Assert.That(point.parent.Q<Label>().resolvedStyle.color, Is.EqualTo(captionColor), id);
            Assert.That(point.resolvedStyle.color, Is.EqualTo(mission.resolvedStyle.color), id);
        }
        var repeat = root.Q<Toggle>("repeatRaid");
        var before = state.repeatAttack;
        simulate.Click(repeat);
        Assert.That(state.repeatAttack, Is.EqualTo(!before));
        simulate.Click(repeat);
        Assert.That(state.repeatAttack, Is.EqualTo(before));
        var language = root.Q<DropdownField>("language");
        int original = language.index;
        try
        {
            language.index = 2;
            yield return null;
            simulate.FrameUpdate();
            inspector.ScrollTo(root.Q("clearRaidPoints"));
            yield return Capture("raid-zh");
            Assert.That(root.Q<Button>("divisionMission").text, Is.EqualTo("独立攻击"));
        }
        finally { language.index = original; }
        yield return null;
        game.World.SetMode("3D");
        yield return new WaitForSecondsRealtime(.35f);
        yield return Capture("raid3d");
        Click("setRally");
        simulate.Click(root.Q("cancelRaidEdit"));
        Assert.That(root.Q("raidNotice").ClassListContains("hidden"));
        Click("clearWaypoint1");
        Assert.That(state.missionRoute, Is.Empty);
        Click("clearRaidPoints");
        Assert.That(state.objectivePosition, Is.Null);
        Assert.That(state.withdrawalPoint, Is.Null);
        game.Select(bb);
        Assert.That(root.Q("divisionPanel").ClassListContains("hidden"), Is.True);
        simulate.FrameUpdate();
        yield return null;
        yield return null;
        Assert.That(root.Q("divisionPanel").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
    }
}
}
#endif
