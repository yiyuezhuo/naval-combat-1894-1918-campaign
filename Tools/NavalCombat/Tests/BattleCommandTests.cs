using NavalCombat.Application;
using NavalCombatCore;
using static NavalCombat.Application.BattleOrderKind;

namespace NavalCombat.Tests;

public sealed class BattleCommandTests
{
    static (BattleSession session, ShipLog actor, ShipLog ally, ShipLog enemy) Start(bool limited = false)
    {
        var s = ScenarioFixture.LoadSession();
        var ships = s.GameState.shipLogsOnMap.ToDictionary(x => x.namedShip.name.english);
        var actor = ships["Rossiya"];
        var root = s.RootGroups.Single(g => g.Walk<ShipLog>().Contains(actor));
        var ally = root.Walk<ShipLog>().First(x => x.IsOnMap() && x != actor);
        if (limited) s.StartRolePlayingBattle(actor.objectId);
        else s.StartBattle(root.objectId);
        return (s, actor, ally, ships["Idzumo"]);
    }

    [Fact]
    public void SharedContactsDoNotGrantLocalSightOrCommandAuthority()
    {
        var (s, actor, ally, enemy) = Start(true);
        foreach (var x in s.GameState.shipLogsOnMap.Where(x => x != actor && x != ally && x != enemy))
            x.mapState = MapState.NotDeployed;
        actor.position = new LatLon(35, 132);
        ally.position = new LatLon(35, 130);
        enemy.position = new LatLon(35, 130.001);
        s.GameState.SetFogOfWar(true);
        var view = s.GetSituation();
        Assert.True(view.Fog);
        Assert.Equal(enemy.objectId, Assert.Single(view.Contacts).Track.Id);
        Assert.Empty(s.GetShipDetail(actor.objectId).Sightings);
        Assert.Throws<InvalidOperationException>(() => s.GetShipDetail(enemy.objectId));
        Assert.Throws<InvalidOperationException>(() => s.GetFormation(enemy.objectId));
        Assert.Throws<InvalidOperationException>(() => s.GetFireControl(enemy.objectId));
        Assert.All(s.ValidateOrders(view.Time, [
            new(AttackConstraint, actor.objectId, enemy.objectId),
            new(Course, ally.objectId, Heading: 100, Knots: 10)
        ]), r => Assert.False(r.Valid));
        ally.position = actor.position.Clone();
        s.GameState.RefreshVisualContacts();
        Assert.Empty(s.GetSituation().Contacts);
        string Reject(string id) => s.ValidateOrders(view.Time, [new(AttackConstraint, actor.objectId, id)]).Single().Reason;
        Assert.Equal(Reject("unknown"), Reject(enemy.objectId));
    }

    [Fact]
    public void InvalidBatchDoesNotApplyEarlierOrdersAndManualTargetsPreserveDoctrine()
    {
        var (s, actor, ally, enemy) = Start();
        var time = s.GetSituation().Time;
        var heading = actor.desiredHeadingDeg;
        BattleOrder move = new(Course, actor.objectId, Heading: 88, Knots: 10);
        var invalid = s.SubmitOrders(time, [move, new(Course, ally.objectId, Heading: double.NaN, Knots: 5)]);
        Assert.False(invalid[1].Valid);
        Assert.All(invalid, r => Assert.False(r.Applied));
        Assert.Equal(heading, actor.desiredHeadingDeg);
        BattleOrder assign = new(ManualBattery, actor.objectId, enemy.objectId, Battery: 0);
        Assert.True(s.ValidateOrders(time, [assign]).Single().Valid);
        Assert.DoesNotContain(s.GetFireControl(actor.objectId), g => g.TargetId == enemy.objectId);
        Assert.True(s.SubmitOrders(time, [assign]).Single().Applied);
        Assert.Equal(AutomaticType.Automatic, actor.doctrine.GetFireAutomaticType());
        Assert.Contains(s.GetFireControl(actor.objectId), g => g.TargetId == enemy.objectId);
        Assert.True(s.SubmitOrders(time, [new(FireDoctrine, actor.objectId, Doctrine: DoctrineSetting.Manual)]).Single().Applied);
        Assert.Equal(AutomaticType.Manual, actor.doctrine.GetFireAutomaticType());
    }

    [Fact]
    public void FormationLoopsAndStaleTurnsAreRejectedAndReportsCoverOneSlice()
    {
        var (s, actor, ally, _) = Start();
        var t = s.GetSituation().Time;
        var a = actor.objectId;
        var b = ally.objectId;
        Assert.All(s.SubmitOrders(t, [new(Course, a, Heading: 90, Knots: 10), new(Course, b, Heading: 90, Knots: 10)]),
            r => Assert.True(r.Applied));
        Assert.False(s.SubmitOrders(t, [new(Follow, b, a), new(Follow, a, b)])[1].Valid);
        Assert.True(s.SubmitOrders(t, [new(Relative, b, a, Yards: 800, Bearing: 160)]).Single().Applied);
        var station = s.GetFormation(a).Single(x => x.ShipId == b);
        Assert.Equal(a, station.ReferenceId);
        Assert.Equal(800d, station.OrderedYards);
        Assert.NotNull(station.ActualYards);
        for (var i = 0; i < 2; i++)
        {
            s.EndTurn(t);
            Assert.Null(s.GetTurnEvents());
            Assert.Throws<InvalidOperationException>(() => s.SubmitOrders(t, []));
            for (var n = 0; n < 5 && s.Speed != SimulationSpeed.Paused; n++) s.AdvanceWallClock(60);
            var report = s.GetTurnEvents();
            Assert.Equal(t, report.Start);
            Assert.Equal(t.AddMinutes(2), report.End);
            Assert.True(s.GetSituation().Paused);
            Assert.Throws<InvalidOperationException>(() => s.EndTurn(t));
            t = report.End;
        }
    }
}
