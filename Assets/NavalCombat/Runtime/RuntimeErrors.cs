using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using App = UnityEngine.Application;

namespace NavalCombat.Unity;

// One history per active game scene. The log callback can run on worker threads.
public sealed class RuntimeErrors : IDisposable
{
    const int Capacity = 100;
    struct Entry
    {
        public int First, Last;
        public DateTime Time;
        public LogType Type;
        public string Message, Stack;
        public string Heading => (First == Last ? $"#{Last}" : $"#{First}–{Last}") + $"   ·   {Time:HH:mm:ss}   ·   {Type}";
    }

    readonly List<Entry> history = new(Capacity);
    int total;
    bool dismissed;
    volatile bool pending;
    readonly VisualElement root;
    VisualElement layer, notice, backdrop;
    Entry[] snapshot;
    int index;
    public bool IsOpen => snapshot != null;

    public RuntimeErrors(VisualElement root)
    {
        this.root = root;
        App.logMessageReceivedThreaded += Capture;
        NavalText.Instance.LanguageChanged += RefreshText;
    }

    public void Dispose()
    {
        App.logMessageReceivedThreaded -= Capture;
        NavalText.Instance.LanguageChanged -= RefreshText;
    }

    static string T(string key, params object[] args) => NavalText.Instance.Text("Ui.Errors." + key, args);

    public static Button LogFolderButton()
    {
        string path = App.consoleLogPath;
        string folder = string.IsNullOrEmpty(path) ? null : Path.GetDirectoryName(path);
        var button = new Button(() => App.OpenURL(new Uri(folder + Path.DirectorySeparatorChar).AbsoluteUri))
            { name = "openLogFolder", text = T("OpenFolder"), tooltip = folder };
        button.SetEnabled(Directory.Exists(folder));
        return button;
    }

    void Capture(string message, string stack, LogType type)
    {
        if (type is not (LogType.Error or LogType.Exception or LogType.Assert)) return;
        lock (history)
        {
            total++;
            // A fault every frame should not evict the first, often more useful, error.
            var entry = history.Count > 0 ? history[^1] : default;
            if (history.Count == 0 || entry.Type != type || entry.Message != message || entry.Stack != stack)
            {
                if (history.Count == Capacity) history.RemoveAt(0);
                entry = new Entry { First = total, Type = type, Message = message, Stack = stack };
                history.Add(entry);
                dismissed = false;
            }
            entry.Time = DateTime.Now;
            entry.Last = total;
            history[^1] = entry;
            pending = !dismissed;
        }
    }

    public bool Contains(VisualElement element) => layer != null && (element == layer || layer.Contains(element));

    // Run before gameplay input and simulation, including when a native dialog is already open.
    public bool HandleInput()
    {
        if (pending && !IsOpen) ShowNotice();
        if (layer?.parent == null) return false;
        if (root[root.childCount - 1] != layer) layer.BringToFront();
        if (!IsOpen) return false;
        if (Keyboard.current?.escapeKey.wasPressedThisFrame == true) Close();
        else if (root.focusController?.focusedElement is VisualElement focused && !Contains(focused))
            layer.Q<Button>("closeErrors").Focus();
        return true;
    }

    void CreateUI()
    {
        layer = Resources.Load<VisualTreeAsset>("Naval/RuntimeErrors").Instantiate();
        layer.pickingMode = PickingMode.Ignore;
        layer.StretchToParentSize();
        notice = layer.Q("errorNotice");
        backdrop = layer.Q("errorBackdrop");
        layer.Q<Button>("viewErrors").clicked += Open;
        layer.Q<Button>("dismissErrors").clicked += () =>
        {
            // Do not let a recurring exception reopen the same notice on every frame.
            lock (history)
            {
                dismissed = true;
                pending = false;
            }
            layer.RemoveFromHierarchy();
            root.RemoveFromClassList("has-error-notice");
        };
        layer.Q<Button>("closeErrors").clicked += Close;
        layer.Q<Button>("olderError").clicked += () => Select(index - 1);
        layer.Q<Button>("newerError").clicked += () => Select(index + 1);
        layer.Q<Button>("copyError").clicked += () => Copy(false);
        layer.Q<Button>("copyAllErrors").clicked += () => Copy(true);
        layer.Q("errorActions").Add(LogFolderButton());
    }

    void ShowNotice()
    {
        Entry last;
        lock (history)
        {
            pending = false;
            last = history[^1];
        }
        if (layer == null) CreateUI();
        if (layer.parent == null) root.Add(layer);
        root.AddToClassList("has-error-notice");
        layer.Q<Label>("errorCount").text = T("Count", last.Last);
        var message = string.IsNullOrWhiteSpace(last.Message) ? last.Type.ToString() : last.Message.TrimStart();
        int end = message.IndexOf('\n');
        layer.Q<Label>("errorLatest").text = end < 0 ? message : message[..end].TrimEnd();
    }

    void RefreshText()
    {
        if (layer?.parent != null) ShowNotice();
    }

    void Open()
    {
        // Keep navigation and the copied report stable while more errors arrive.
        lock (history) snapshot = history.ToArray();
        notice.style.display = DisplayStyle.None;
        backdrop.style.display = DisplayStyle.Flex;
        layer.Q<Label>("errorTitle").text = T("Count", snapshot[^1].Last);
        layer.Q<Button>("olderError").text = T("Older");
        layer.Q<Button>("newerError").text = T("Newer");
        layer.Q<Button>("openLogFolder").text = T("OpenFolder");
        Select(snapshot.Length - 1);
        layer.Q<Button>("closeErrors").Focus();
    }

    void Select(int position)
    {
        index = position;
        var entry = snapshot[index];
        layer.Q<Label>("errorIndex").text = entry.Heading;
        layer.Q<Label>("errorMessage").text = entry.Message;
        layer.Q<Label>("errorStack").text = entry.Stack;
        layer.Q<ScrollView>("errorScroll").scrollOffset = Vector2.zero;
        layer.Q<Button>("olderError").SetEnabled(index > 0);
        layer.Q<Button>("newerError").SetEnabled(index < snapshot.Length - 1);
        layer.Q<Button>("copyError").text = T("Copy");
        layer.Q<Button>("copyAllErrors").text = T("CopyAll");
    }

    void Copy(bool all)
    {
        var report = new StringBuilder().AppendLine($"{App.productName} v{App.version} · {UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}");
        foreach (var entry in all ? snapshot : new[] { snapshot[index] })
            report.AppendLine().AppendLine(entry.Heading).AppendLine(entry.Message).AppendLine(entry.Stack);
        GUIUtility.systemCopyBuffer = report.ToString();
        var button = layer.Q<Button>(all ? "copyAllErrors" : "copyError");
        button.text = T("Copied");
        button.schedule.Execute(() => button.text = T(all ? "CopyAll" : "Copy")).StartingIn(1500);
    }

    void Close()
    {
        snapshot = null;
        backdrop.style.display = DisplayStyle.None;
        notice.style.display = DisplayStyle.Flex;
    }
}
