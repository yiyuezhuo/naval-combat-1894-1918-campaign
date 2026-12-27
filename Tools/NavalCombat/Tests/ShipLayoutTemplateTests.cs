using NavalCombat.Application;
using NavalCombat.Application.Editing;
using NavalCombatCore;
using T = ShipLayoutTemplate;
using K = ShipGraphicPartKind;

namespace NavalCombat.Tests;

public sealed class ShipLayoutTemplateTests
{
    static readonly Lazy<ShipClassFile> Catalog=new(()=>new ShipClassFile(
        Path.Combine(AppContext.BaseDirectory,"TestData","ShipClasses.xml")));

    static ShipClassEditing Automatic(string name)
    {
        var editor=new ShipClassEditing();
        editor.Open(Catalog.Value.Classes.Single(c=>c.name.english==name));
        var ship=editor.Ship;
        ship.graphicParameters=null;
        ship.appearanceReviewedAtUtc=null;
        foreach(var tube in ship.torpedoSector.mountLocationRecords)tube.torpedoGraphic=new();
        editor.SetAppearanceReviewed(false);
        editor.Saved();
        return editor;
    }
    static ShipGraphicPart[] Parts(ShipClassGraphicLayout layout,K kind)=>
        layout.Parts.Where(p=>p.Kind==kind).OrderByDescending(p=>p.Y).ToArray();

    [Theory]
    [InlineData("Almirante Brown",T.CentralBattery,1)]
    [InlineData("Sachsen",T.CentralBattery,4)]
    [InlineData("Ting Yuen",T.ForwardEchelon,2)]
    [InlineData("Chin Yen (1896)",T.ForwardEchelon,2)]
    [InlineData("Inflexible",T.Echelon,2)]
    [InlineData("Capitan Prat",T.Diamond,2)]
    [InlineData("Admiral Nakhimov (1887)",T.Diamond,1)]
    [InlineData("Imperator Nicolai I",T.SingleEnd,2)]
    [InlineData("Matsushima",T.SingleEnd,1)]
    [InlineData("Yoshino",T.ProtectedCruiser,2)]
    [InlineData("Naniwa",T.ProtectedCruiser,1)]
    [InlineData("Minotaur (Defence, 1909, APC)",T.ArmoredCruiser,4)]
    [InlineData("Mikasa",T.PreDreadnought,2)]
    [InlineData("Majestic (1895)",T.PreDreadnought,2)]
    [InlineData("Danton (1911)",T.PreDreadnought,5)]
    [InlineData("Gangut (1914)",T.MultipleCentreline,2)]
    [InlineData("Fusō (1915)",T.MultipleCentreline,2)]
    [InlineData("Brandenburg (1893)",T.MultipleCentreline,2)]
    [InlineData("Queen Elizabeth (Warspite, 1915)",T.Superfiring,2)]
    [InlineData("30-Knotters 1894-95 Class",T.Turtleback,3)]
    [InlineData("Wickes (1918)",T.LongForecastle,4)]
    public void SelectionUsesGeometryAndKeepsAllRecords(string name,T expected,int funnels)
    {
        var e=Automatic(name);
        var input=ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship);
        input.name="Anonymous";
        var layout=ShipGraphicLayoutBuilder.Build(input);
        Assert.Equal(expected,layout.Template);
        Assert.Empty(layout.Warnings);
        Assert.Equal(funnels,Parts(layout,K.Funnel).Length);
        var guns=Parts(layout,K.Gun);
        Assert.Equal(input.batteryRecords.Sum(b=>b.mountLocationRecords.Count),guns.Length);
        foreach(var gun in guns)
        {
            var record=input.batteryRecords[gun.BatteryIndex].mountLocationRecords[gun.RecordIndex];
            Assert.Equal(record.objectId,gun.MountRecordId);
            Assert.Equal(record.barrels,gun.Barrels);
            Assert.Equal(gun.RestAngle,ShipGraphicLayoutBuilder.Constrain(record,gun.RestAngle),7);
        }
        Assert.Null(input.graphicParameters);
        Assert.False(e.Dirty);
    }

    [Fact]
    public void CrossDeckPairsAreStaggeredAndAnExplicitChoiceCanChangeTheirHand()
    {
        var e=Automatic("Ting Yuen");
        ShipGraphicPart[] Pair()=>Parts(e.StructureLayout(),K.Gun).Where(g=>g.BatteryIndex==0).ToArray();
        var guns=Pair();
        Assert.True(guns[0].X>0 && guns[0].Y>guns[1].Y+.06 && guns[1].Y>.1);
        e.SetLayoutTemplate(T.Echelon);
        guns=Pair();
        Assert.True(guns[0].X<0 && guns[0].Y>0 && guns[1].Y<0);
    }

    [Fact]
    public void CentrelineWellsAlternateWithFunnelsAndLinkedTiersRemainOrdered()
    {
        foreach(var name in new[]{"Fusō (1915)","Gangut (1914)"})
        {
            var layout=Automatic(name).StructureLayout();
            var guns=Parts(layout,K.Gun).Where(g=>g.BatteryIndex==0).ToArray();
            var stacks=Parts(layout,K.Funnel);
            Assert.All(guns,g=>Assert.Equal(0,g.X));
            int n=guns.Length/2;
            Assert.True(guns[n-2].Y>stacks[0].Y && stacks[0].Y>guns[n-1].Y);
            Assert.True(guns[n-1].Y>stacks[1].Y && stacks[1].Y>guns[n].Y);
            if(n==3)
            {
                Assert.True(guns[1].Z>=guns[0].Z+guns[0].Height);
                Assert.True(guns[^2].Z>=guns[^1].Z+guns[^1].Height);
            }
        }
    }

    [Fact]
    public void RaisedSternSupportsAutomaticLaunchersAndManualHeightRemainsFixed()
    {
        var e=Automatic("Imperator Nicolai I");
        var layout=e.StructureLayout();
        var poop=layout.Parts.Single(s=>s.StructureId=="auto-poop");
        var tube=Parts(layout,K.DeckTorpedo).Last();
        Assert.True(poop.Overlaps(tube.X,tube.Y));
        Assert.Equal(poop.Z+poop.Height,tube.Z,6);
        var g=e.Ship.torpedoSector.mountLocationRecords[tube.RecordIndex].torpedoGraphic;
        g.customPosition=true;g.y=-.29;g.z=7.1;
        Assert.Equal(g.z,Parts(e.StructureLayout(),K.DeckTorpedo).Single(t=>t.RecordIndex==tube.RecordIndex).Z);
    }

    [Fact]
    public void BroadsidePortsUseBothTiersOfAFullHeightBattery()
    {
        var e=Automatic("Mikasa");
        void Check()
        {
            var layout=e.StructureLayout();
            var ports=Parts(layout,K.Gun).Where(g=>g.Appearance==ShipGunAppearance.Casemate).ToArray();
            Assert.Equal(4,ports.Count(g=>g.Z>layout.Freeboard));
            Assert.Equal(10,ports.Count(g=>g.Z+g.Height<layout.Freeboard));
            Assert.Empty(layout.Warnings);
        }
        Check();
        e.CustomizeStructures();
        Check();
    }

    [Theory]
    [InlineData("Iowa")]
    [InlineData("Danton (1911)")]
    [InlineData("Lord Nelson (1908)")]
    public void WingTurretsStayBelowTheBridge(string name)
    {
        var layout=Automatic(name).StructureLayout();
        var wing=Parts(layout,K.Gun).Where(g=>g.Appearance==ShipGunAppearance.Turret && g.X!=0).ToArray();
        Assert.NotEmpty(wing);
        Assert.All(wing,g=>Assert.Equal(layout.Freeboard+.65,g.Z,6));
        Assert.Empty(layout.Warnings);
    }

    [Fact]
    public void LegacyMountWithOmittedDimensionsKeepsItsOriginalEnvelope()
    {
        var e=Automatic("Itsukushima");
        var main=Parts(e.StructureLayout(),K.Gun).Single(g=>g.BatteryIndex==0);
        Assert.Equal(ShipGunAppearance.HoodedShield,main.Appearance);
        e.Ship.graphicParameters=new() {mounts={new() {batteryId=main.BatteryId,mountRecordId=main.MountRecordId,
            appearance=ShipGunAppearance.Turret,y=.25,z=5}}};
        var before=Parts(e.StructureLayout(),K.Gun).Single(g=>g.BatteryIndex==0);
        e.SetLayoutTemplate(T.Conventional);
        var after=Parts(e.StructureLayout(),K.Gun).Single(g=>g.BatteryIndex==0);
        Assert.Equal((before.Width,before.Length,before.BarbetteDiameter),(after.Width,after.Length,after.BarbetteDiameter));
    }

    [Fact]
    public void SelectingATemplateKeepsPartialMountOverridesAndSourceNotes()
    {
        var e=Automatic("Capitan Prat");
        var wing=Parts(e.StructureLayout(),K.Gun).First(g=>g.BatteryIndex==0 && g.X>0);
        e.SetAppearanceDocumentation("Source","Notes");
        var g=e.Ship.graphicParameters;
        g.mounts.Add(new() {batteryId=wing.BatteryId,mountRecordId=wing.MountRecordId,
            appearance=ShipGunAppearance.Turret,x=.32,y=-.06,z=6.5,restAngle=96});
        e.SetLayoutTemplate(T.Conventional);
        var fixedGun=Parts(e.StructureLayout(),K.Gun).Single(m=>m.MountRecordId==wing.MountRecordId);
        Assert.Equal((.32,-.06,6.5,96d),(fixedGun.X,fixedGun.Y,fixedGun.Z,fixedGun.RestAngle));
        e.SetLayoutTemplate(T.Automatic);
        Assert.Same(g,e.Ship.graphicParameters);
        Assert.Equal("Notes",g.notes);
        Assert.Single(g.mounts);
    }

    [Fact]
    public void TemplateRoundTripsAndDoesNotReplaceCustomStructures()
    {
        var e=Automatic("30-Knotters 1894-95 Class");
        e.SetLayoutTemplate(T.LongForecastle);
        Assert.Equal(AppearanceReviewStatus.Unreviewed,e.Ship.AppearanceStatus);
        e.SetAppearanceReviewed(true);
        e.Open(e.Ship);
        Assert.Equal(T.LongForecastle,e.Ship.graphicParameters.layoutTemplate);
        Assert.Equal(AppearanceReviewStatus.Reviewed,e.Ship.AppearanceStatus);
        var bow=Parts(e.StructureLayout(),K.Deck).First();
        Assert.NotEqual(ShipStructureStyle.Turtleback,bow.StructureStyle);
        e.CustomizeStructures();
        e.SetLayoutTemplate(T.Turtleback);
        Assert.Equal(T.LongForecastle,e.Ship.graphicParameters.layoutTemplate);
        Assert.Equal(bow.Length,Parts(e.StructureLayout(),K.Deck).First().Length);
        e.ResetStructures();
        Assert.Equal(T.LongForecastle,e.StructureLayout().Template);
        e.SetLayoutTemplate(T.Automatic);
        Assert.Null(e.Ship.graphicParameters);
        Assert.Equal(AppearanceReviewStatus.Procedural,e.Ship.AppearanceStatus);
        var turtle=Parts(e.StructureLayout(),K.Deck).First();
        Assert.Equal(ShipStructureStyle.Turtleback,turtle.StructureStyle);
        Assert.True(bow.Length>turtle.Length);
    }
}
