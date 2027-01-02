using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    public NavalReplayPlayer Replay { get; private set; }
    public static string ReplayDirectory => Path.Combine(UnityEngine.Application.persistentDataPath, "NavalReplays");
    bool replayFromReport;
    string replayPreviousMode;
    bool replayPreviousFollow;

    void AddReplayActions(VisualElement parent, bool report)
    {
        var scenario = Session.GameState.scenarioState;
        if (scenario.dateTime <= scenario.beginDateTime) return;
        if (report && Session.Phase == BattlePhase.Ended)
            ActionButton(parent, Message("Watch replay","再生","观看回放","觀看回放"),
                () => ExportReplay(true)).name = "watchReplay";
        ActionButton(parent, Message("Save replay","リプレイを保存","保存回放","儲存回放"),
            () => ExportReplay(false)).name = "saveReplay";
    }

    void ReplayError(string message) =>
        PushDialog(Message("Replay unavailable","再生できません","无法使用回放","無法使用回放"), Text(message));

    void ExportReplay(bool watch)
    {
        string temp = null;
        try
        {
            var tape = NavalReplay.FromState(Session.GameState, Session.ScenarioTitle, Session.TimeZoneOffset);
            if (watch) { OpenReplay(tape, true); return; }
            Directory.CreateDirectory(ReplayDirectory);
            string title = string.Join("_", tape.Title.Split(Path.GetInvalidFileNameChars())).Trim();
            if (title.Length > 80) title = title[..80];
            var path = Path.Combine(ReplayDirectory, $"{DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}  {title}.ncr");
            using (var file = new FileStream(path + ".partial", FileMode.CreateNew, FileAccess.Write))
            {
                temp = file.Name;
                tape.Save(file);
            }
            File.Move(temp, path);
            temp = null;
            PushDialog(Message("Replay saved","リプレイを保存しました","回放已保存","回放已儲存"), Text(path));
        }
        catch (Exception e)
        {
            if (temp != null)
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            ReplayError(e.Message);
        }
    }

    void OpenReplayLibrary()
    {
        if (busy || CurrentScreen != "archive") return;
        try
        {
            var body = new VisualElement();
            body.AddToClassList("grow");
            body.Add(Text(ReplayDirectory));
            var scroll = new ScrollView();
            scroll.AddToClassList("grow");
            body.Add(scroll);
            if (Directory.Exists(ReplayDirectory))
            {
                foreach (var file in new DirectoryInfo(ReplayDirectory).EnumerateFiles("*.ncr").OrderByDescending(x => x.LastWriteTimeUtc))
                {
                    using (var header = file.OpenRead())
                        if (!NavalReplay.HasCurrentFormat(header)) continue;
                    string label = $"{Path.GetFileNameWithoutExtension(file.Name)}   ·   {file.Length / 1048576d:0.00} MB";
                    var row = ActionButton(scroll, label, () =>
                    {
                        try
                        {
                            using var stream = file.OpenRead();
                            OpenReplay(NavalReplay.Load(stream), false);
                        }
                        catch (Exception e) { ReplayError(e.Message); }
                    });
                    row.AddToClassList("replay-file");
                    row.tooltip = file.FullName;
                }
            }
            if (scroll.childCount == 0)
                scroll.Add(Text(Message("Save a replay from the battle menu or the after action report.",
                    "戦闘メニューまたは戦闘報告からリプレイを保存できます。",
                    "可从战斗菜单或战后报告保存回放。","可從戰鬥選單或戰後報告儲存回放。")));
            PushDialog(Message("Naval replays","海戦リプレイ","海战回放","海戰回放"), body, size: "medium");
        }
        catch (Exception e) { ReplayError(e.Message); }
    }

    void OpenReplay(NavalReplay tape, bool fromReport)
    {
        if (Replay != null || busy || (fromReport ? Session?.Phase != BattlePhase.Ended : CurrentScreen != "archive")) return;
        replayFromReport = fromReport;
        replayPreviousMode = World.ViewMode;
        replayPreviousFollow = World.Follow;
        try
        {
            ClearDialogs();
            ShowScreen("replay");
            Replay = new NavalReplayPlayer(tape, source);
            Replay.Display.GunneryShotsResolved += OnShots;
            World.Attach(Replay.Display);
            World.Follow = false;
            World.FrameBattleStart(false, null);
            World.SetMode("Chart");
            World.ViewCamera.cullingMask = ~(1 << NavalWorld.PreviewLayer);
            World.enabled = true;
            coastline.Load(World, Q<DropdownField>("coastline").value);
            audioPlayer.Attach(Replay.Display, World);
            BuildReplayControls();
            SyncReplay();
        }
        catch (Exception e)
        {
            ExitReplay();
            ReplayError(e.GetBaseException().Message);
        }
    }

    void ExitReplay()
    {
        journal?.Dispose();
        journal = null;
        replayPanel?.RemoveFromHierarchy();
        replayPanel = null;
        replayMap = null;
        replaySlider = null;
        replayRate = null;
        replayClock = replayElapsed = replayInfo = null;
        replayPlay = replayEvents = replayChart = replayModels = replayFollow = null;
        replayLabels.Clear();
        replaySelection = null;
        if (Replay != null)
        {
            Replay.Display.GunneryShotsResolved -= OnShots;
            audioPlayer.StopEffects();
            audioPlayer.Detach();
            if (World.Session == Replay.Display) World.DetachReplay();
            Replay.Dispose();
            Replay = null;
        }
        if (replayFromReport)
        {
            World.Attach(Session);
            World.SelectedId = selection?.objectId;
            World.Follow = replayPreviousFollow;
            World.FrameBattleStart(false, null);
            World.SetMode(replayPreviousMode);
            coastline.Load(World, Q<DropdownField>("coastline").value);
            audioPlayer.Attach(Session, World);
            ShowScreen("battle");
            OpenReportPage(false);
        }
        else
        {
            ShowScreen("archive");
            if (chosen != null) Preview(chosen);
        }
    }
}
