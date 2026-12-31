using NavalCombat.Application;
using NavalCombat.Avalonia.Resources;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    public void ShowPointMenu(LatLon point, Vector2 panelPosition)
    {
        CloseContext();
        if (Session?.GameState == null || point == null || !double.IsFinite(point.LatDeg) ||
            Math.Abs(point.LatDeg) > 90 || !double.IsFinite(point.LonDeg)) return;
        var location = new LatLon(point.LatDeg, MeasureUtils.NormalizeAngle(point.LonDeg + 180) - 180);
        var ship = SelectedShip;
        var menu = contextMenu = new VisualElement { name = "tacticalContextMenu", userData = location };
        menu.AddToClassList("tactical-context");
        var details = ActionButton(menu, L("PointDetails"), () => OpenPointDetails(location));
        details.name = "contextPointDetails";
        details.AddToClassList("context-item");
        bool canLaunch = Session.Phase == BattlePhase.Running && ship != null && Session.IsPlayerShip(ship)
            && ship.IsOnMap() && ship.operationalState == ShipOperationalState.Operational;
        var launch = ActionButton(menu, L("BolLaunch"), () => OpenBearingOnlyLaunch(ship, location), canLaunch);
        launch.name = "contextBolLaunch";
        launch.AddToClassList("context-item");
        if (!canLaunch) launch.tooltip = L("BolSelectShip");
        var waypoint = ActionButton(menu, L("AppendWaypoint"), () =>
        {
            CloseContext();
            Tactical(() => Session.AppendWaypoint(ship.objectId, location));
        }, CanManeuver(ship) && !ship.IsSurpriseCommandChangeBlocked());
        waypoint.name = "contextAppendWaypoint";
        waypoint.AddToClassList("context-item");
        if (canLaunch && ship.IsManeuverLeader() && Session.CanOrderTorpedoDivision(ship))
        {
            const TorpedoMission raid = TorpedoMission.IndependentAttack;
            var title = ship.TorpedoPlan?.mission == raid ? NavalCombatStrings.EnumLabel(raid) : L("SwitchToRaid");
            var heading = new Label(title) { name = "contextRaidTitle" };
            menu.Add(heading);
            void Mark(string key, Action action)
            {
                var button = ActionButton(menu, L(key), () => { CloseContext(); Tactical(action); });
                button.name = "context" + key;
                button.AddToClassList("context-item");
            }
            Mark("RaidObjective", () => ChangeDivisionMission(ship, raid, objective: location));
            Mark("RaidWaypoint", () => ChangeDivisionMission(ship, raid, waypoint: location));
            Mark("RaidRally", () => ChangeDivisionMission(ship, raid, rally: location));
            Mark("RaidExit", () => ChangeDivisionMission(ship, raid, exit: location));
        }
        root.Add(menu);
        LayoutContextMenu(menu, panelPosition, new());
        details.Focus();
    }

    static string PointCoordinates(LatLon point) =>
        $"{Math.Abs(point.LatDeg):F5}°{(point.LatDeg < 0 ? "S" : "N")}   {Math.Abs(point.LonDeg):F5}°{(point.LonDeg < 0 ? "W" : "E")}";

    static string PointRange(double yards, double bearing) =>
        L("PointRange", yards, yards / MeasureUtils.navalMileToYard,
            yards > 0 ? $"{MeasureUtils.NormalizeAngle(Math.Round(bearing, 1)):000.0}°" : "—");

    void OpenPointDetails(LatLon point)
    {
        var state = Session.GameState.scenarioState;
        var time = ScenarioState.GetDateTimeOffset(DateTime.SpecifyKind(state.dateTime, DateTimeKind.Utc), point.LonDeg);
        var sun = state.GetSunPosition(point);
        var moon = state.GetMoonState(point);
        var body = new ScrollView { name = "pointDetails" };
        void Fact(string label, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("point-fact");
            row.Add(Text(label, "point-caption"));
            row.Add(Text(value, "point-value"));
            body.Add(row);
        }
        Fact(L("PointPosition"), PointCoordinates(point));
        Fact(L("PointLocalTime"), $"{time:yyyy-MM-dd HH:mm:ss}   UTC{time:zzz}");
        if (SelectedShip is { } ship && ship.IsOnMap() && Session.CanDisplay(ship))
        {
            // As in the cursor readout, a contact is measured at its displayed position.
            var origin = IsSelectedContact ? World.Unproject(World.DisplayPosition(ship)) : ship.position;
            var (yards, bearing) = MeasureUtils.MeasurePoint(origin, point);
            Fact(L("PointFrom", IsSelectedContact ? ContactTitle() : NavalDisplayNames.Ship(ship)), PointRange(yards, bearing));
        }
        Fact(L("PointSun"), NavalText.Instance.GetEnum(sun.GetDayNightLevel()) + "\n" +
            L("PointSkyAngles", sun.azimuthDeg, sun.altitudeDeg));
        Fact(L("PointMoon"), L("PointMoonLight", moon.LitFraction * 100, L(state.HasMoonlightAt(point) ? "Moonlight" : "NoMoonlight")) +
            "\n" + L("PointSkyAngles", moon.AzimuthDeg, moon.AltitudeDeg));
        PushDialog(L("PointDetails"), body);
    }

    void OpenBearingOnlyLaunch(ShipLog ship, LatLon point)
    {
        if (Session.Phase != BattlePhase.Running || !Session.IsPlayerShip(ship) ||
            !ship.IsOnMap() || ship.operationalState != ShipOperationalState.Operational)
        {
            OpenCommandError(L("BolSelectShip"));
            return;
        }
        var solution = BearingOnlySolution.Evaluate(ship, point);
        var body = new ScrollView { name = "bolLaunch" };
        body.Add(Text(NavalDisplayNames.Ship(ship) + "  →  " + PointCoordinates(point), "section-title"));
        body.Add(Text(PointRange(solution.DistanceYards, solution.BearingDeg)));
        if (solution.Tubes.Count == 0)
        {
            body.Add(Text(L("BolNoTubes")));
            PushDialog(L("BolLaunch"), body);
            return;
        }
        if (solution.Setting is { } setting)
            body.Add(Text(L("BolSetting", setting.speedKnots, setting.rangeYards)));
        if (!ship.torpedoSectorStatus.CanLaunch())
            body.Add(Text(L("BolWait", Math.Ceiling(ship.torpedoSectorStatus.salvoReassessmentSeconds))));

        var error = Text("", "validation-error");
        foreach (var tube in solution.Tubes)
        {
            var mount = ship.torpedoSectorStatus.mountStatus[tube.MountIndex];
            string number = (tube.MountIndex + 1).ToString();
            if (mount.barrels > 1) number += "." + (tube.TubeIndex + 1);
            var row = new VisualElement { name = "bolTube" + number, userData = tube };
            row.AddToClassList("point-fact");
            var caption = Text(L("BolTube", number) + "\n" + NavalText.Instance.GetEnum(mount.MountRecord.mountLocation), "point-caption");
            caption.tooltip = mount.MountRecord.SummaryArcs();
            row.Add(caption);
            var status = Text(tube.Blocks.HasFlag(TorpedoFireBlock.NoSolution) ? L("BolChoosePoint") :
                TorpedoReadiness(tube.Blocks, solution.Conflict), "point-value");
            status.EnableInClassList("bol-ready", tube.CanFire);
            row.Add(status);
            var fire = ActionButton(row, L("BolFire"), () =>
            {
                try
                {
                    Session.LaunchBearingOnlyTorpedo(ship.objectId, point, tube.MountIndex, tube.TubeIndex);
                    CloseDialog();
                    RefreshSelection(true);
                    NotifyUser(L("BolLaunched", NavalDisplayNames.Ship(ship), number, solution.BearingDeg));
                }
                catch (Exception e) when (e is ArgumentException or InvalidOperationException)
                {
                    error.text = L("BolUnavailable");
                    body.ScrollTo(error);
                }
            }, tube.CanFire);
            fire.AddToClassList("bol-fire");
            body.Add(row);
        }
        body.Add(error);
        PushDialog(L("BolLaunch"), body);
    }
}
