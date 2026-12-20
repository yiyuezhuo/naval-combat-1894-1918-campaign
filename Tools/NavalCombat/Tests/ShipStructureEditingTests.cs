using NavalCombat.Application.Editing;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class ShipStructureEditingTests
{
    static ShipClassEditing New(){var e=new ShipClassEditing();e.New();return e;}
    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void MovingRootStructuresDoesNotTreatWeaponsAsTheirParent(bool torpedo,bool attachedToDeck)
    {
        var e=New();var battery=torpedo?null:e.AddBattery();e.AddMount(battery,MountLocation.Forward,false);
        var s=e.AddStructure(ShipGraphicPartKind.Funnel);s.attachedToDeck=attachedToDeck;
        var start=e.StructurePart(s.objectId);
        for(int i=0;i<20;i++)
        {
            var x=start.X+i*.002;var y=start.Y+i*.003;var z=start.Z+i*.01;
            e.MoveStructure(s,x,y,z,false);var actual=e.StructurePart(s.objectId);
            Assert.Equal(x,actual.X,8);Assert.Equal(y,actual.Y,8);Assert.Equal(z,actual.Z,8);
        }
    }
    [Fact]
    public void CustomizingPreservesVisibleGeometryAndWeaponAutomation()
    {
        var e=New();var b=e.AddBattery();var auto=e.AddMount(b,MountLocation.Forward,false);var exact=e.AddExactMount(b,.3,-.3,7,false);
        var before=e.StructureLayout();var mounts=YYZ.XmlUtils.ToXML(e.Ship.graphicParameters.mounts);
        var speed=e.Ship.speedKnots;var damage=e.Ship.damagePoint;
        e.CustomizeStructures();var after=e.StructureLayout();
        Assert.True(e.CustomStructures);Assert.Equal(mounts,YYZ.XmlUtils.ToXML(e.Ship.graphicParameters.mounts));Assert.Null(e.Graphic(auto));
        Assert.Equal(before.Parts.Select(p=>(p.Kind,p.X,p.Y,p.Z,p.Width,p.Length,p.Height)),after.Parts.Select(p=>(p.Kind,p.X,p.Y,p.Z,p.Width,p.Length,p.Height)));
        Assert.Equal(speed,e.Ship.speedKnots);Assert.Equal(damage,e.Ship.damagePoint);
        Assert.Equal(e.Ship.graphicParameters.structures.Count,e.Ship.graphicParameters.structures.Select(s=>s.objectId).Distinct().Count());
    }
    [Fact]
    public void AttachKeepsWorldPoseThenFollowsParentAndHullScale()
    {
        var e=New();var parent=e.AddStructure(ShipGraphicPartKind.Deckhouse);var child=e.AddStructure(ShipGraphicPartKind.Funnel);
        var before=e.StructurePart(child.objectId);e.AttachStructure(child,parent);
        Assert.Equal(before.Z,e.StructurePart(child.objectId).Z,8);
        child.z=0;parent.x=.2;parent.y=.1;parent.height=5;e.StructureChanged(parent);
        var part=e.StructurePart(child.objectId);Assert.Equal(.2,part.X,8);Assert.Equal(.1,part.Y,8);Assert.Equal(e.StructureLayout().Freeboard+5,part.Z,8);
        var width=part.Width*e.Ship.beamFoot;var x=part.X*e.Ship.beamFoot;e.Ship.beamFoot*=2;
        part=e.StructurePart(child.objectId);Assert.Equal(width*2,part.Width*e.Ship.beamFoot,8);Assert.Equal(x*2,part.X*e.Ship.beamFoot,8);
    }
    [Fact]
    public void AttachmentCyclesAreRejectedAndMalformedLegacyCyclesAreBounded()
    {
        var e=New();var a=e.AddStructure(ShipGraphicPartKind.Deckhouse);var b=e.AddStructure(ShipGraphicPartKind.Deckhouse);
        e.AttachStructure(b,a);Assert.False(e.CanAttachStructure(a,b));Assert.Throws<ArgumentException>(()=>e.AttachStructure(a,b));
        a.parentId=b.objectId;Assert.Contains(e.StructureLayout().Warnings,w=>w.Contains("cycle"));
    }
    [Fact]
    public void SymmetrySynchronizesGeometryAndMovementButCanBeUnlinked()
    {
        var e=New();var s=e.AddStructure(ShipGraphicPartKind.Funnel);s.x=.3;e.SetStructureSymmetry(s,true);var mate=e.StructurePartner(s);
        Assert.NotNull(mate);s.height=11;s.style=ShipStructureStyle.RoundFunnel;s.rakeDegrees=20;e.StructureChanged(s);
        e.MoveStructure(s,.25,.2,12,false);var a=e.StructurePart(s.objectId);var b=e.StructurePart(mate.objectId);
        Assert.Equal(-a.X,b.X,8);Assert.Equal(a.Y,b.Y,8);Assert.Equal(a.Z,b.Z,8);Assert.Equal(s.height,mate.height);Assert.Equal(s.style,mate.style);Assert.Equal(s.rakeDegrees,mate.rakeDegrees);
        e.SetStructureSymmetry(s,false);Assert.Null(e.StructurePartner(s));Assert.Null(e.StructurePartner(mate));Assert.NotNull(e.Structure(mate.objectId));
    }
    [Fact]
    public void MirroredChildrenAttachToTheirMirroredParents()
    {
        var e=New();var parent=e.AddStructure(ShipGraphicPartKind.Deckhouse);parent.x=.25;e.SetStructureSymmetry(parent,true);
        var child=e.AddStructure(ShipGraphicPartKind.Funnel);e.MoveStructure(child,.25,.1,10,false);e.AttachStructure(child,parent);e.SetStructureSymmetry(child,true);
        var mate=e.StructurePartner(child);Assert.Equal(e.StructurePartner(parent).objectId,mate.parentId);
        e.MoveStructure(parent,.35,.2,8,false);Assert.Equal(-e.StructurePart(child.objectId).X,e.StructurePart(mate.objectId).X,8);Assert.Equal(e.StructurePart(child.objectId).Z,e.StructurePart(mate.objectId).Z,8);
    }
    [Fact]
    public void PairedChildrenStayMirroredWhenTheirSharedSupportMovesOffCenter()
    {
        var e=New();var parent=e.AddStructure(ShipGraphicPartKind.Deckhouse);var child=e.AddStructure(ShipGraphicPartKind.Funnel);
        e.MoveStructure(child,.2,0,8,false);e.AttachStructure(child,parent);e.SetStructureSymmetry(child,true);
        e.MoveStructure(parent,.1,.2,6,false);var mate=e.StructurePartner(child);
        Assert.Equal(-e.StructurePart(child.objectId).X,e.StructurePart(mate.objectId).X,8);
        Assert.Equal(e.StructurePart(child.objectId).Y,e.StructurePart(mate.objectId).Y,8);
    }
    [Fact]
    public void CenterSnapDoesNotCreateADuplicateOnTheCenterline()
    {
        var e=New();var s=e.AddStructure(ShipGraphicPartKind.Mast);e.MoveStructure(s,.01,.1,4,true);e.SetStructureSymmetry(s,true);
        Assert.Equal(0,e.StructurePart(s.objectId).X);Assert.Null(e.StructurePartner(s));
        e.MoveStructure(s,.01,.1,4,false);Assert.Equal(.01,e.StructurePart(s.objectId).X);
    }
    [Fact]
    public void DeletingSupportKeepsChildrenInPlaceAndRemovesBothMirrors()
    {
        var e=New();var parent=e.AddStructure(ShipGraphicPartKind.Deckhouse);parent.x=.2;e.SetStructureSymmetry(parent,true);var partnerId=parent.mirrorId;
        var child=e.AddStructure(ShipGraphicPartKind.Funnel);e.AttachStructure(child,parent);child.z=0;var before=e.StructurePart(child.objectId);
        e.DeleteStructure(parent);var after=e.StructurePart(child.objectId);
        Assert.Null(e.Structure(parent.objectId));Assert.Null(e.Structure(partnerId));Assert.Equal("",child.parentId);Assert.True(child.attachedToDeck);
        Assert.Equal((before.X,before.Y,before.Z),(after.X,after.Y,after.Z));
    }
    [Fact]
    public void MainBridgeControlsObserverAndSurvivesFileRoundTripAndClone()
    {
        var e=New();var parent=e.AddStructure(ShipGraphicPartKind.Deckhouse);var bridge=e.AddStructure(ShipGraphicPartKind.Bridge);e.AttachStructure(bridge,parent);bridge.z=2;bridge.y=-.3;bridge.name.english="Aft bridge";
        e.Ship.graphicParameters.customObserver=true;e.SetMainBridge(bridge);
        var original=e.StructureLayout().Observer;parent.height+=3;e.StructureChanged(parent);Assert.Equal(original.Z+3,e.StructureLayout().Observer.Z,8);
        var reopened=new ShipClassEditing();reopened.Open(ShipClassEditing.Copy(e.Ship));
        Assert.Equal(e.StructureLayout().Observer,reopened.StructureLayout().Observer);Assert.False(reopened.Ship.graphicParameters.customObserver);
        var clone=e.Duplicate("copy");var main=clone.graphicParameters.structures.Single(s=>s.objectId==clone.graphicParameters.mainBridgeId);
        Assert.NotEqual(bridge.objectId,main.objectId);Assert.Equal("Aft bridge",main.name.english);Assert.Contains(clone.graphicParameters.structures,s=>s.objectId==main.parentId);
    }
    [Fact]
    public void ResetAndPartCopyPreserveWeaponSettings()
    {
        var e=New();var b=e.AddBattery();var m=e.AddExactMount(b,.3,.3,4,true);var s=e.AddStructure(ShipGraphicPartKind.Mast);s.x=.3;e.SetStructureSymmetry(s,true);
        var copy=e.DuplicateStructure(s);Assert.NotEqual(s.objectId,copy.objectId);Assert.Equal("",copy.mirrorId);Assert.Equal(s.height,copy.height);
        var mounts=YYZ.XmlUtils.ToXML(e.Ship.graphicParameters.mounts);e.ResetStructures();
        Assert.False(e.CustomStructures);Assert.Empty(e.Ship.graphicParameters.structures);Assert.Equal(mounts,YYZ.XmlUtils.ToXML(e.Ship.graphicParameters.mounts));Assert.NotNull(e.Partner(m));
    }
    [Fact]
    public void OldAbsoluteStructuresRemainAtTheSameElevation()
    {
        var e=New();e.Ship.graphicParameters=new(){replaceStructures=true,structures=new(){new(){kind=ShipGraphicPartKind.Funnel,z=9,height=5}}};
        var reopened=new ShipClassEditing();reopened.Open(e.Ship);var s=reopened.Ship.graphicParameters.structures.Single();
        Assert.False(reopened.Dirty);Assert.NotEmpty(s.objectId);Assert.Equal(9,reopened.StructurePart(s.objectId).Z);
    }
    [Fact]
    public void RoundFunnelHasACircularFootprintAndRaisedDeckSupportsAutomaticGuns()
    {
        var e=New();var funnel=e.AddStructure(ShipGraphicPartKind.Funnel);funnel.style=ShipStructureStyle.RoundFunnel;
        var part=e.StructurePart(funnel.objectId);Assert.Equal(part.Width*e.Ship.beamFoot,part.Length*e.Ship.lengthFoot,8);
        var deck=e.AddStructure(ShipGraphicPartKind.Deck);deck.y=.32;deck.height=7;
        var b=e.AddBattery();var m=e.AddMount(b,MountLocation.Forward,false);
        var gun=e.StructureLayout().Parts.Single(p=>p.MountRecordId==m.objectId);Assert.True(gun.Z>=e.StructureLayout().Freeboard+7);
    }

    [Fact]
    public void AutomaticHeightUsesDeckCentreButNeedsMoreThanRoofEdgeContact()
    {
        var surface=new ShipGraphicStructure {kind=ShipGraphicPartKind.Deck,attachedToDeck=true,z=0,width=.4,length=.2,height=2};
        var position=new ShipGraphicMountOverride {batteryId="b",mountRecordId="m",heightMode=GunHeightMode.Automatic,
            x=.21,y=0,width=.12,length=.04,appearance=ShipGunAppearance.Shield};
        var input=new ShipClassPlaceholderRenderInput {
            graphicParameters=new(){freeboard=4,replaceStructures=true,structures=new(){surface},mounts=new(){position}},
            batteryRecords=new(){new(){objectId="b",mountLocationRecords=new(){new(){objectId="m"}}}}
        };
        double Height()=>ShipGraphicLayoutBuilder.Build(input).Parts.Single(p=>p.Kind==ShipGraphicPartKind.Gun).Z;

        Assert.Equal(4,Height());
        position.x=.19;
        Assert.Equal(6,Height());
        surface.kind=ShipGraphicPartKind.Deckhouse;
        Assert.Equal(4,Height());
        position.x=.13;
        Assert.Equal(6,Height());
        surface.halfOutline=new OutlineStation[]{new(.5,-.5),new(.5,0),new(.2,.03),new(.5,.05),new(.5,.5)};
        Assert.Equal(4,Height()); // A narrow recess between the centre and the front edge.
        position.heightMode=GunHeightMode.Manual;
        position.z=9;
        Assert.Equal(9,Height());
    }

    [Theory]
    [InlineData("Brooklyn")]
    [InlineData("Texas")]
    [InlineData("Inflexible")]
    public void GeneratedHouseClearsWingBasesAndKeepsItsShapeWhenCustomized(string name)
    {
        var file=new ShipClassFile(Path.Combine(AppContext.BaseDirectory,"TestData","ShipClasses.xml"));
        var e=new ShipClassEditing();
        e.Open(file.Classes.Single(s=>s.name.english==name));
        // Exercise the generator even when the catalog supplies a hand-authored hull and mounts.
        e.Ship.graphicParameters=null;
        var layout=e.StructureLayout();
        var house=layout.Parts.Single(p=>p.StructureId=="auto-deckhouse");
        var wings=layout.Parts.Where(p=>p.Kind==ShipGraphicPartKind.Gun && p.X!=0 && p.Appearance==ShipGunAppearance.Turret).ToArray();
        Assert.Empty(layout.Warnings);
        Assert.Equal(2,wings.Length);
        Assert.True(ShipGraphicPart.ValidOutline(house.HalfOutline));
        double beam=e.Ship.beamFoot*.3048, length=e.Ship.lengthFoot*.3048;
        foreach(var wing in wings)
        {
            Assert.Equal(layout.Freeboard+.65,wing.Z,8);
            double radius=wing.BarbetteDiameter/2;
            Assert.False(house.Overlaps(wing.X,wing.Y,radius/beam,radius/length));
        }
        foreach(var funnel in layout.Parts.Where(p=>p.Kind==ShipGraphicPartKind.Funnel))
            foreach(int end in new[]{-1,1})
                Assert.True(house.Overlaps(funnel.X+funnel.Width/2,funnel.Y+end*funnel.Length/2));

        e.CustomizeStructures();
        var custom=e.StructureLayout();
        Assert.Equal(house.HalfOutline,custom.Parts.First(p=>p.Kind==ShipGraphicPartKind.Deckhouse).HalfOutline);
        Assert.Equal(layout.Parts.Select(p=>p.Z),custom.Parts.Select(p=>p.Z));
    }
}
