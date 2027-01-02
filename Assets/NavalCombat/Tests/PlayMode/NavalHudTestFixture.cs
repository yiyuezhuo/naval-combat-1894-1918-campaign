#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using NavalCombat.Application;
using NavalCombat.Unity;
using NavalCombatCore;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEngine.UIElements.TestFramework;

namespace NavalCombat.Tests
{

public abstract class NavalHudTestFixture : RuntimeUITestFixture
{
    protected NavalGame game;

    const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    void CloseDialogs() => typeof(NavalGame).GetMethod("ClearDialogs", Flags).Invoke(game, new object[] { false });

    protected IEnumerator OpenArchive()
    {
        yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/NavalCombat/Scenes/NavalCombat.unity",
            new LoadSceneParameters(LoadSceneMode.Single));
        game = Object.FindAnyObjectByType<NavalGame>();
        yield return new WaitUntil(() => game.Ready);
        SetUIContent(game.GetComponent<UIDocument>());
        CloseDialogs();
        yield return null;
    }

    protected IEnumerator OpenFleet(string scenario, string flagship,
        BattleParticipationMode participation = BattleParticipationMode.FleetCommand, bool fogOfWar = false)
    {
        yield return OpenArchive();
        rootVisualElement.Q<Toggle>("scenarioFogOfWar").SetValueWithoutNotify(fogOfWar);
        var loading = game.OpenScenarioAsync(scenario);
        yield return new WaitUntil(() => loading.IsCompleted);
        loading.GetAwaiter().GetResult();
        var session = game.Session;
        var lead = session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == flagship);
        typeof(NavalGame).GetField("selectedPost", Flags).SetValue(game,
            session.RootGroups.Single(g => g.objectId == session.GetSideId(lead)));
        game.StartParticipation(participation);
        session.SetSimulationSpeed(SimulationSpeed.Paused);
        CloseDialogs();
        game.Select(lead);
        yield return null;
    }

    protected static IEnumerator SavePreview(string folder, string state)
    {
        if (!Directory.Exists(folder) || UnityEngine.Application.isBatchMode) yield break;
        yield return new WaitForEndOfFrame();
        var image = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes($"{folder}/{state}.png", image.EncodeToPNG());
        Object.Destroy(image);
    }
}
}
#endif
