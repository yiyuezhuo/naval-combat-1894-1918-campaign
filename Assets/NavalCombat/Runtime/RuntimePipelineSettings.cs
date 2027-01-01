using UnityEngine.UIElements;

namespace NavalCombat.Unity;

// Use the package's existing driver. Server lifetime is independent of any settings dialog or scene.
public static class RuntimePipelineSettings
{
#if UNITY_EDITOR
    // Pipeline 1.0.1's DontSave driver can outlive its configuration between Play sessions
    // when domain reload is disabled. Let OnDestroy close the server and clear Instance.
    [UnityEditor.InitializeOnLoadMethod]
    static void RegisterPlayModeCleanup()
    {
        UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    static void OnPlayModeChanged(UnityEditor.PlayModeStateChange state)
    {
        if (state != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
        var driver = global::Unity.Pipeline.RuntimePipelineBootstrap.Instance;
        if (driver && (driver.gameObject.hideFlags & UnityEngine.HideFlags.DontSaveInEditor) != 0)
            UnityEngine.Object.DestroyImmediate(driver.gameObject);
    }
#endif

    public static void AddTo(VisualElement parent)
    {
        // Match Unity.Pipeline.asmdef. Development and release can be enabled independently.
#if UNITY_EDITOR || (ENABLE_RUNTIME_PIPELINE_DEV && (UNITY_INCLUDE_INSTRUMENTATION || ENABLE_PROFILER)) || (ENABLE_RUNTIME_PIPELINE && !UNITY_INCLUDE_INSTRUMENTATION && !ENABLE_PROFILER)
        var driver = global::Unity.Pipeline.RuntimePipelineBootstrap.Instance;
        if (!driver) return;

        var group = new VisualElement { name = "runtimePipeline" };
        var status = new Label { name = "pipelineStatus" };
        var hint = new Label { name = "pipelineHint" };
        var action = new Button { name = "pipelineAction" };
        group.Add(status);
        group.Add(hint);
        group.Add(action);

        bool failed = false;
        bool running = false;
        int port = 0;
        var text = NavalText.Instance;
        void Refresh()
        {
            if (!driver)
            {
                group.style.display = DisplayStyle.None;
                return;
            }
            running = driver.IsServerRunning;
            port = driver.ActualPort;
            status.text = running
                ? text.Text("Ui.Pipeline.Listening", port)
                : text.Text("Ui.Pipeline.Stopped");
            status.EnableInClassList("listening", running);
            hint.text = text.Text(failed ? "Ui.Pipeline.Failed" : "Ui.Pipeline.Hint");
            hint.EnableInClassList("failed", failed);
            action.text = text.Text(running ? "Ui.Pipeline.Stop" : "Ui.Pipeline.Start");
        }

        action.clicked += () =>
        {
            if (!driver || running != driver.IsServerRunning) { Refresh(); return; }
            if (running) driver.StopServer();
            else driver.StartServer();
            failed = driver.IsServerRunning == running;
            Refresh();
        };
        group.RegisterCallback<AttachToPanelEvent>(_ =>
        {
            text.LanguageChanged += Refresh;
            Refresh();
        });
        group.RegisterCallback<DetachFromPanelEvent>(_ => text.LanguageChanged -= Refresh);
        // The driver can also be started or stopped by the host.
        group.schedule.Execute(() =>
        {
            if (driver && (running != driver.IsServerRunning || port != driver.ActualPort))
            {
                failed = false;
                Refresh();
            }
        }).Every(1000);
        parent.Add(group);
#endif
    }
}
