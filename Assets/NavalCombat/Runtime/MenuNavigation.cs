using UnityEngine;
using UnityEngine.SceneManagement;

namespace NavalCombat.Unity;

// Remember the entry point across tactical sorties and campaign restarts.
public static class MenuNavigation
{
    public const string Campaign = "CampaignPrototype3";
    public const string Scenarios = "NavalCombat";
    public const string Shipyard = "ShipClassEditor";
    public static string Entry { get; private set; }
    public static string InitialScenario { get; private set; }
    public static string ReturnLabel => NavalText.Instance.Text("Ui.Main.Return");
    static bool continueCampaign;
    static bool openTutorials;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset()
    {
        Entry = null;
        InitialScenario = null;
        continueCampaign = false;
        openTutorials = false;
    }

    public static void Open(string scene, bool resume = false, string scenario = null)
    {
        Entry = scene;
        InitialScenario = scenario;
        continueCampaign = resume;
        SceneManager.LoadScene(scene);
    }

    public static bool TakeContinueRequest()
    {
        bool resume = continueCampaign;
        continueCampaign = false;
        return resume;
    }

    public static bool TakeTutorialRequest()
    {
        bool requested = openTutorials;
        openTutorials = false;
        return requested;
    }

    public static void Return() => ReturnToMenu(false);
    public static void ReturnToTutorial() => ReturnToMenu(true);

    static void ReturnToMenu(bool showTutorials)
    {
        Reset();
        openTutorials = showTutorials;
        SceneManager.LoadScene("MainMenu");
    }
}
