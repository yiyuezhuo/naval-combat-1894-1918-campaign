using NavalCombat.Application;
using NavalCombat.Application.Editing;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class ShipMountClearanceTests
{
    static ShipClassPlaceholderRenderInput Automatic(string name)
    {
        var file=new ShipClassFile(Path.Combine(AppContext.BaseDirectory,"TestData","ShipClasses.xml"));
        var input=ShipClassPlaceholderRenderAdapter.CreateRenderInput(file.Classes.Single(c=>c.name.english==name));
        input.graphicParameters=null;
        foreach(var tube in input.torpedoMountRecords)tube.torpedoGraphic=null;
        return input;
    }

    [Theory]
    [InlineData("Charlemagne (1899)")]
    [InlineData("Wickes (1918)")]
    [InlineData("30-Knotters 1894-95 Class")]
    [InlineData("S 90")]
    [InlineData("Boiki")]
    [InlineData("Bezstrashni")]
    public void LaunchersStayOnTheDeckAndClearOfMasts(string name)
    {
        var input=Automatic(name);
        var layout=ShipGraphicLayoutBuilder.Build(input);
        var (length,beam)=ShipGraphicLayoutBuilder.Dimensions(input);
        Assert.Empty(layout.Warnings);
        var tubes=layout.Parts.Where(p=>p.Kind==ShipGraphicPartKind.DeckTorpedo).ToList();
        Assert.NotEmpty(tubes);
        foreach(var t in tubes)
        {
            Assert.Equal(0,t.RestAngle);
            for(int j=0;j<=20;j++)
            {
                double y=t.Y+(t.BarrelStart+t.BarrelLength*j/20)/length;
                var edge=layout.HullPortPosition(true,1,y,layout.Freeboard);
                Assert.True(edge.X>=Math.Abs(t.X)+t.Width/2);
                Assert.DoesNotContain(layout.Parts,s=>s.Kind==ShipGraphicPartKind.Mast &&
                    Math.Abs(s.Y-y)*length<Math.Max(.12,s.Width*beam/2) &&
                    Math.Abs(s.X-t.X)<s.Width/2+t.Width/2);
            }
            Assert.DoesNotContain(tubes,o=>o!=t && Math.Abs(o.Y-t.Y)<(o.Length+t.Length)/2 &&
                Math.Abs(o.X-t.X)<(o.Width+t.Width)/2);
        }
    }

    [Theory]
    [InlineData("Danton (1911)")]
    [InlineData("Minotaur (Defence, 1909, APC)")]
    [InlineData("Capitan Prat")]
    [InlineData("Nevada (1916)")]
    public void DifferentGroupsReserveBarbettesTogether(string name)
    {
        var input=Automatic(name);
        var (length,beam)=ShipGraphicLayoutBuilder.Dimensions(input);
        var layout=ShipGraphicLayoutBuilder.Build(input);
        Assert.Empty(layout.Warnings);
        var guns=layout.Parts.Where(p=>p.Kind==ShipGraphicPartKind.Gun).ToArray();
        Assert.Equal(input.batteryRecords.Sum(b=>b.mountLocationRecords.Count),guns.Length);
        foreach(var p in guns.Where(p=>p.BarbetteDiameter>0))
        {
            Assert.Equal(input.batteryRecords[p.BatteryIndex].mountLocationRecords[p.RecordIndex].barrels,p.Barrels);
            foreach(var q in guns.Where(q=>q.BarbetteDiameter>0 && q!=p))
            {
                double dx=(p.X-q.X)*beam,dy=(p.Y-q.Y)*length;
                Assert.True(Math.Sqrt(dx*dx+dy*dy)>=(p.BarbetteDiameter+q.BarbetteDiameter)/2);
            }
        }
    }

    [Fact]
    public void PairedWingTurretsFitTheTaperWithoutMovingOrResizingAnOverride()
    {
        var input=Automatic("Korietz");
        var layout=ShipGraphicLayoutBuilder.Build(input);
        var (length,beam)=ShipGraphicLayoutBuilder.Dimensions(input);
        var pair=layout.Parts.Where(p=>p.BatteryIndex==0).OrderBy(p=>p.X).ToArray();
        Assert.Empty(layout.Warnings);
        Assert.Equal(2,pair.Length);
        Assert.Equal(pair[0].Y,pair[1].Y,8);
        Assert.Equal(-pair[0].X,pair[1].X,8);
        foreach(var gun in pair)
        {
            var radius=gun.BarbetteDiameter/2;
            Assert.True(Math.Abs(gun.X)*beam>=radius);
            var edge=layout.HullPortPosition(true,1,gun.Y+radius/length,layout.Freeboard);
            Assert.True(edge.X*beam>=Math.Abs(gun.X)*beam+radius-.0001);
        }
        var authored=new ShipGraphicMountOverride {batteryId=pair[0].BatteryId,mountRecordId=pair[0].MountRecordId,
            x=-.17,y=.26,z=4.4,width=.33,length=.054,appearance=ShipGunAppearance.Turret,restAngle=285};
        input.graphicParameters=new(){mounts=new(){authored}};
        var fixedGun=ShipGraphicLayoutBuilder.Build(input).Parts.Single(p=>p.MountRecordId==authored.mountRecordId);
        Assert.Equal((authored.x,authored.y,authored.z,authored.restAngle),(fixedGun.X,fixedGun.Y,fixedGun.Z,fixedGun.RestAngle));
        Assert.Equal(authored.width,fixedGun.Width,8);
        Assert.Equal(authored.length,fixedGun.Length,8);
    }

    [Fact]
    public void OnlyTheIdlePoseChangesAndStaysWithinItsArc()
    {
        var mount=new PlaceholderMountRenderRecord {objectId="m",mountLocation=PlaceholderMountLocation.Forward,
            barrels=1,mountArcs=new(){new(){startDeg=0,CoverageDeg=60}}};
        var input=new ShipClassPlaceholderRenderInput {
            graphicParameters=new(){replaceStructures=true,structures=new(){new(){kind=ShipGraphicPartKind.Funnel,
                objectId="stack",y=.355,width=.05,length=.008,attachedToDeck=true,z=0,height=6}}},
            batteryRecords=new(){new(){shellSizeInch=6,barrelLengthCalibers=45,mountLocationRecords=new(){mount}}}
        };
        var layout=ShipGraphicLayoutBuilder.Build(input);
        var gun=layout.Parts.Single(p=>p.Kind==ShipGraphicPartKind.Gun);
        Assert.Empty(layout.Warnings);
        Assert.InRange(gun.RestAngle,1,60);
        Assert.Equal(gun.RestAngle,ShipGraphicLayoutBuilder.Direction(gun,input));
        Assert.Equal(0,ShipGraphicLayoutBuilder.ResolveDirection(gun,mount,0));
        Assert.True(double.IsNaN(mount.mountDirectionDeg));

        mount.mountArcs[0].CoverageDeg=1;
        var shifted=ShipGraphicLayoutBuilder.Build(input);
        Assert.Empty(shifted.Warnings);
        var moved=shifted.Parts.Single(p=>p.Kind==ShipGraphicPartKind.Gun);
        Assert.NotEqual(gun.Y,moved.Y);
        Assert.InRange(moved.RestAngle,0,1);

        // Only a short slot now remains between two structures, facing the forward wall.
        input.graphicParameters.structures[0].length=.35;
        input.graphicParameters.structures[0].y=.525;
        input.graphicParameters.structures.Add(new(){kind=ShipGraphicPartKind.Funnel,
            objectId="aft",y=.10,width=.10,length=.40,attachedToDeck=true,z=0,height=6});
        var blocked=ShipGraphicLayoutBuilder.Build(input);
        Assert.Contains(blocked.Warnings,w=>w.Contains("rest angle") && w.Contains("gun 1.1") && w.Contains("Funnel"));
        Assert.Equal(0,blocked.Parts.Single(p=>p.Kind==ShipGraphicPartKind.Gun).RestAngle);
    }

    [Fact]
    public void ACustomLauncherPlacedLastIsReservedBeforeAutomaticWeapons()
    {
        var input=new ShipClassPlaceholderRenderInput {
            graphicParameters=new(){replaceStructures=true},
            batteryRecords=new(){new(){shellSizeInch=5,mountLocationRecords=new(){
                new(){mountLocation=PlaceholderMountLocation.Midship,barrels=1}}}},
            torpedoMountRecords=new(){
                new(){mountLocation=PlaceholderMountLocation.Midship,torpedoMounting=TorpedoMounting.Trainable},
                new(){mountLocation=PlaceholderMountLocation.Midship,torpedoMounting=TorpedoMounting.Trainable,
                    torpedoGraphic=new(){customPosition=true,z=4,stowedAngle=90,tubeLength=6}}}
        };
        var layout=ShipGraphicLayoutBuilder.Build(input);
        Assert.Empty(layout.Warnings);
        var fixedTube=layout.Parts.Single(p=>p.Kind==ShipGraphicPartKind.DeckTorpedo && p.RecordIndex==1);
        Assert.Equal((0d,0d,4d,90d),(fixedTube.X,fixedTube.Y,fixedTube.Z,fixedTube.RestAngle));
        Assert.All(layout.Parts.Where(p=>p!=fixedTube),p=>Assert.True(Math.Abs(p.Y)>p.Length/2));
        Assert.Equal(layout.Parts,ShipGraphicLayoutBuilder.Build(input).Parts);
    }

    [Fact]
    public void ImpossibleDeckSizeWarnsAndKeepsEveryMount()
    {
        var input=new ShipClassPlaceholderRenderInput {type=PlaceholderShipType.Destroyer,
            torpedoMountRecords=new(){new(){barrels=2,torpedoMounting=TorpedoMounting.Trainable,
                torpedoGraphic=new(){tubeLength=150,tubePivot=.2,tubeSplay=12}}}};
        var layout=ShipGraphicLayoutBuilder.Build(input);
        Assert.Contains(layout.Warnings,s=>s.Contains("launcher 1") && s.Contains("deck area"));
        Assert.Contains(layout.Parts,p=>p.Kind==ShipGraphicPartKind.DeckTorpedo && p.Barrels==2);
    }
}
