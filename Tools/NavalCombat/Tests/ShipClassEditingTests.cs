using NavalCombat.Application.Editing;
using NavalCombat.Application;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class ShipClassEditingTests
{
    static ShipClassEditing New(){var e=new ShipClassEditing();e.New();return e;}

    [Fact]
    public void SharedPlanScalePreservesHullLengthsAcrossDifferentBeams()
    {
        var battleship=new ShipClassPlaceholderRenderInput {type=PlaceholderShipType.Battleship,lengthFoot=308,beamFoot=59};
        var boat=new ShipClassPlaceholderRenderInput {type=PlaceholderShipType.TorpedoBoat,lengthFoot=127,beamFoot=12};
        var settings=new ShipClassPlaceholderImageRenderSettings {
            canvasWidth=960,canvasHeight=200,hullPadding=10,lineWidth=3,weaponScale=1,bowSharpness=1,sternFullness=1
        };
        double Fit(ShipClassPlaceholderRenderInput input)=>ShipClassPlaceholderImageRendererCore.FittedPixelsPerMeter(
            input,ShipGraphicLayoutBuilder.Build(input),settings);
        settings.pixelsPerMeter=Math.Min(Fit(battleship),Fit(boat));

        int HullPixels(ShipClassPlaceholderRenderInput input)
        {
            var plan=ShipClassPlaceholderImageRendererCore.Render(input,settings,
                ShipClassPlaceholderImageRendererCore.RenderVariant.Blueprint);
            int first=plan.width,last=-1;
            for(int x=0;x<plan.width;x++)
            {
                if(plan.pixels[(plan.width*(plan.height/2)+x)*4+3]==0)continue;
                first=Math.Min(first,x);
                last=x;
            }
            Assert.InRange(first,1,plan.width/2);
            Assert.InRange(last,plan.width/2,plan.width-2);
            return last-first+1;
        }
        double ratio=(double)HullPixels(battleship)/HullPixels(boat);
        Assert.InRange(ratio,2.38,2.48);
    }

    [Fact]
    public void ClassPlanShowsPlacedLightGunsAndIgnoresBroadsideTotals()
    {
        var ship=New().Ship;
        var roof=new ShipGraphicStructure {objectId="roof",attachedToDeck=true};
        ship.graphicParameters=new() {replaceStructures=true,structures={roof}};
        var settings=new ShipClassPlaceholderImageRenderSettings {
            canvasWidth=640,canvasHeight=160,lineWidth=1,weaponScale=1,bowSharpness=1,sternFullness=1
        };
        byte[] Plan()=>ShipClassPlaceholderImageRendererCore.Render(
            ShipClassPlaceholderRenderAdapter.CreateRenderInput(ship),settings,
            ShipClassPlaceholderImageRendererCore.RenderVariant.Blueprint).pixels;

        var empty=Plan();
        ship.rapidFireBatteryRecords.Add(new() {barrelsLevelPort=[8],barrelsLevelStarboard=[8]});
        Assert.Equal(empty,Plan());
        roof.fittings=[ShipDeckFitting.Create(ShipFittingKind.PedestalGun)];
        var fitted=Plan();
        Assert.NotEqual(empty,fitted);
        ship.rapidFireBatteryRecords.Clear();
        Assert.Equal(fitted,Plan());
    }

    [Fact]
    public void AppearanceReviewSurvivesSaveAndRequiresRenewalAfterVisualEdits()
    {
        var e=New();
        e.SetAppearanceReviewed(true);
        Assert.Null(e.Ship.appearanceReviewedAtUtc);
        e.CustomizeStructures();
        Assert.Equal(AppearanceReviewStatus.Unreviewed,e.Ship.AppearanceStatus);
        e.SetAppearanceReviewed(true);
        var reviewed=e.Ship.appearanceReviewedAtUtc.Value;
        Assert.Equal(DateTimeKind.Utc,reviewed.Kind);
        e.Open(e.Ship);
        e.Ship.name.english="Renamed";
        e.Changed();
        Assert.Equal(reviewed,e.Ship.appearanceReviewedAtUtc);
        Assert.Equal(AppearanceReviewStatus.Unreviewed,e.Duplicate("Copy").AppearanceStatus);
        e.Ship.graphicParameters.structures[0].height+=.5;
        e.Changed();
        Assert.Null(e.Ship.appearanceReviewedAtUtc);
        e.ResetStructures();
        Assert.Equal(AppearanceReviewStatus.Procedural,e.Ship.AppearanceStatus);
        Assert.Null(e.Ship.graphicParameters);
    }

    [Fact]
    public void OnlyExplicitTorpedoAppearanceSettingsCountAsManual()
    {
        var e=New();
        var mount=e.AddMount(null,MountLocation.Forward,false);
        var tube=Assert.IsType<TorpedoMountRecord>(mount);
        Assert.Equal(AppearanceReviewStatus.Procedural,e.Ship.AppearanceStatus);
        tube.torpedoGraphic.installation=TorpedoInstallation.AboveWaterInHull;
        Assert.Equal(AppearanceReviewStatus.Unreviewed,e.Ship.AppearanceStatus);
    }

    [Fact]
    public void SponsonJoinsTheShellAtBothEndsAndKeepsTheAuthoredHandles()
    {
        var e=New();
        OutlineStation[] path={new(.4,-.5){followHull=true,bulwarkHeight=.8},
            new(.4,-.2){followHull=true,sponsonProjection=.75,bulwarkHeight=.16},
            new(.4,.2){followHull=true,bulwarkHeight=.8},new(.4,.5)};
        e.Ship.graphicParameters=new(){replaceStructures=true,structures={
            new(){objectId="weather",kind=ShipGraphicPartKind.Deck,width=.8,length=.24,halfOutline=path}}};
        var input=ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship);
        var beam=ShipGraphicLayoutBuilder.Dimensions(input).Beam;
        var layout=ShipGraphicLayoutBuilder.Build(input);
        var deck=layout.Parts.Single(p=>p.StructureId=="weather");
        Assert.Equal(4,deck.OutlineControlIndices.Length);
        foreach(var v in deck.HalfOutline)
        {
            // The test segment lies in the parallel midbody of the default hull.
            double projection=Math.Abs(v.y)<.2?.75*(1-Math.Pow(v.y/.2,2)):0;
            Assert.Equal(.5*beam+projection,deck.Width*beam*v.x,8);
            Assert.Equal(v.y < -.2 ? .8 : v.y < .2 ? .16 : v.y < .5 ? .8 : 0,v.bulwarkHeight);
        }
        Assert.Contains(deck.HalfOutline,v=>Math.Abs(v.y)<1e-9);
        var saved=ShipGraphicLayoutBuilder.EditableParameters(input).structures.Single(s=>s.objectId=="weather");
        Assert.Equal(path,saved.halfOutline);
    }

    [Fact]
    public void BulwarksFollowOnlyTheirOwnSegmentAndLeaveTheDeckHeightUnchanged()
    {
        var e=New();
        OutlineStation[] path={new(.5,-.5){followHull=true,bulwarkHeight=1.5},
            new(.5,0){followHull=true,bulwarkHeight=.18},new(.5,.5)};
        e.Ship.graphicParameters=new(){replaceStructures=true,structures={
            new(){objectId="waist",kind=ShipGraphicPartKind.Deck,length=.4,height=.06,halfOutline=path}}};
        e.Open(e.Ship);
        var p=e.StructureLayout().Parts.Single(v=>v.StructureId=="waist");
        Assert.Equal(.06,p.Height);
        Assert.True(p.HalfOutline.Length>path.Length);
        Assert.All(p.HalfOutline,v=>Assert.Equal(v.y < 0 ? 1.5 : v.y < .5 ? .18 : 0, v.bulwarkHeight));
        Assert.Equal(path,e.Ship.graphicParameters.structures.Single().halfOutline);
    }

    [Fact]
    public void HullBindingUsesActualDeckAndPreservesFreeEndsAndAuthoredHandles()
    {
        var e=New();
        OutlineStation[] controls={new(.2,-.5),new(.45,-.35){followHull=true,insetMeters=.35},new(.45,.3),new(.2,.5)};
        e.Ship.graphicParameters=new(){replaceStructures=true,
            hullHalfOutline=new OutlineStation[]{new(0,-.5),new(.5,0),new(0,.5)},
            insetDeckHalfOutline=new OutlineStation[]{new(0,-.5),new(.39,0),new(0,.5)},
            structures={new(){objectId="deck",width=.4,length=.4,halfOutline=controls}}};
        e.Open(e.Ship);
        var g=e.Ship.graphicParameters;
        foreach(var mid in new[]{.39,.34})
        {
            g.insetDeckHalfOutline[1].x=mid;
            var input=ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship);
            var part=ShipGraphicLayoutBuilder.Build(input).Parts.Single(p=>p.StructureId=="deck");
            var beam=ShipGraphicLayoutBuilder.Dimensions(input).Beam;
            Assert.Equal(4,part.OutlineControlIndices.Length);
            Assert.Equal(.08,part.Width*part.HalfOutline[0].x,10);
            Assert.Equal(mid-.35/beam,part.Width*part.HalfOutline.Single(p=>p.y==0).x,10);
            var saved=ShipGraphicLayoutBuilder.EditableParameters(input).structures.Single(p=>p.objectId=="deck");
            Assert.Equal(.4,saved.width);
            Assert.Equal(controls,saved.halfOutline);
        }
    }

    [Theory]
    [InlineData(.1,0,0)]
    [InlineData(0,.45,0)]
    [InlineData(0,0,1000)]
    public void InvalidHullBindingKeepsManualOutline(double x,double y,double inset)
    {
        var e=New();
        OutlineStation[] controls={new(.5,-.5){followHull=true,insetMeters=inset},new(.5,.5)};
        e.Ship.graphicParameters=new(){replaceStructures=true,
            structures={new(){objectId="deck",x=x,y=y,length=.4,halfOutline=controls}}};
        var layout=e.StructureLayout();
        var part=layout.Parts.Single(p=>p.StructureId=="deck");
        Assert.Null(part.OutlineControlIndices);
        Assert.Equal(controls,part.HalfOutline);
        Assert.Contains(layout.Warnings,w=>w.Contains("Invalid hull edge binding"));
    }

    [Theory]
    [InlineData("RJH - The Battle of Tsushima.scen.xml")]
    [InlineData("RJS - Six-Six Fleet vs Combined Pacific Fleets.scen.xml")]
    public void BorodinoSecondaryTurretsAreTwinsInCatalogAndScenario(string scenario)
    {
        var session = ScenarioFixture.LoadSession(scenario);
        session.StartObserverBattle();
        var ships = session.GameState.shipLogs.Where(s => s.shipClass?.name.english == "Borodino").ToArray();
        Assert.Equal(4, ships.Length);
        foreach (var ship in ships)
        {
            var batteries = ship.shipClass.batteryRecords;
            var secondary = batteries.Single(b => b.shellSizeInch == 6);
            var mounts = ship.batteryStatus[batteries.IndexOf(secondary)].mountStatus;
            Assert.Equal(6, secondary.mountLocationRecords.Count);
            Assert.Equal(6, mounts.Count);
            Assert.All(secondary.mountLocationRecords, m => Assert.Equal(2, m.barrels));
            Assert.All(mounts, m => Assert.Equal(2, m.barrels));
        }
    }

    [Fact]
    public void InsetDeckPreservesLocalShouldersAndFullLowerBeam()
    {
        var e=New();
        var path=new OutlineStation[]{new(0,-.5),new(.34,-.077),new(.45,0),new(.34,.077),new(0,.5)};
        e.Ship.graphicParameters=new(){insetDeckHalfOutline=path,stemProjection=2,sternProjection=1.25};
        e.Open(e.Ship);
        var edit=ShipGraphicLayoutBuilder.EditableParameters(ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship));
        Assert.Equal(path,edit.insetDeckHalfOutline);
        Assert.NotSame(e.Ship.graphicParameters.insetDeckHalfOutline,edit.insetDeckHalfOutline);
        Assert.Equal(2,edit.stemProjection);
        Assert.Equal(1.25,edit.sternProjection);
        var l=e.StructureLayout();
        Assert.Equal(.45,l.HullPortPosition(true,1,0,l.Freeboard).X,10);
        Assert.Equal(-.34,l.HullPortPosition(true,-1,.077,l.Freeboard).X,10);
        Assert.Equal(.5,l.HullPortPosition(true,1,0,0).X,10);
        Assert.True(l.HullXAtDepth(.5,.077,.5)>(.34+.5)/2);
        Assert.Equal(.3,l.HullXAtDepth(.3,.077,0),10);
        e.Ship.graphicParameters.insetDeckHalfOutline=Array.Empty<OutlineStation>();
        var fallback=ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship));
        Assert.Null(fallback.InsetDeck);
        Assert.Equal(.45,fallback.HullXAtDepth(.5,0,1),10);
    }

    [Theory]
    [InlineData(.9, 1, .9)]
    [InlineData(1, 1, 1)]
    [InlineData(1.25, .8, 1)]
    public void HullSectionPreservesBeamAndInterpolatesBetweenRings(double ratio, double top, double bottom)
    {
        var e=New();
        e.Ship.graphicParameters=new(){waterlineToDeckBeam=ratio};
        e.Open(e.Ship);
        var editable=ShipGraphicLayoutBuilder.EditableParameters(ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship));
        Assert.Equal(ratio,editable.waterlineToDeckBeam);
        var layout=e.StructureLayout();
        var z=ShipGraphicLayoutBuilder.HullBottomZ;
        Assert.Equal(top*.5,layout.HullPortPosition(true,1,0,layout.Freeboard).X,10);
        Assert.Equal(-bottom*.5,layout.HullPortPosition(true,-1,0,z).X,10);
        Assert.Equal((top+bottom)*.25,layout.HullPortPosition(true,1,0,(layout.Freeboard+z)/2).X,10);
    }

    [Fact]
    public void HullOutlinePreservesStationsAndCannotOvershoot()
    {
        var path=new OutlineStation[]{new(0,-.5),new(.2,-.48),new(.5,-.15),new(.5,0),new(.1,.2),new(.22,.35),new(0,.5)};
        var curve=new ShipHullOutline(path);
        for(int i=1;i<path.Length;i++)
        {
            var a=path[i-1];var b=path[i];
            Assert.Equal(a.x,curve.Breadth(a.y),12);
            for(int j=0;j<=100;j++)
                Assert.InRange(curve.Breadth(a.y+(b.y-a.y)*j/100),Math.Min(a.x,b.x)-1e-10,Math.Max(a.x,b.x)+1e-10);
        }
        var e=New();
        e.Ship.graphicParameters=new(){hullHalfOutline=path};
        e.Open(e.Ship);
        Assert.Equal(path,e.Ship.graphicParameters.hullHalfOutline);
        var editable=ShipGraphicLayoutBuilder.EditableParameters(ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship));
        Assert.Equal(path,editable.hullHalfOutline);
        Assert.NotSame(e.Ship.graphicParameters.hullHalfOutline,editable.hullHalfOutline);
        var layout=e.StructureLayout();
        foreach(var p in path){
            Assert.Contains((p.x,p.y),layout.Hull);
            Assert.Contains((-p.x,p.y),layout.Hull);
        }
    }

    [Fact]
    public void InvalidHullOutlineFallsBackToUnchangedAutomaticHull()
    {
        var e=New();
        var g=e.Ship.graphicParameters=new(){bowFullness=1.02,sternFullness=1.25};
        var automatic=e.StructureLayout().Hull;
        foreach(var point in new OutlineStation[]{new(.1,0),new(.6,.3),new(double.NaN,.3),new(.1,double.NaN)})
        {
            g.hullHalfOutline=new OutlineStation[]{new(0,-.5),new(.5,0),point,new(0,.5)};
            var layout=e.StructureLayout();
            Assert.Equal(automatic,layout.Hull);
            Assert.Contains(layout.Warnings,w=>w.Contains("Invalid hull outline"));
        }
    }

    [Fact]
    public void FittedBoatDeckAndLinoleumSurviveReopenAndRespectRoofWidth()
    {
        var e = New();
        var s = e.AddStructure(ShipGraphicPartKind.Deckhouse);
        s.style = ShipStructureStyle.BoatDeck;
        s.topMaterial = ShipTopMaterial.Linoleum;
        s.halfOutline = new OutlineStation[] { new(.5,-.5), new(.5,.5) };
        e.Open(e.Ship);
        var boatDeck = e.StructurePart(s.objectId);
        Assert.Equal(ShipStructureStyle.Standard, boatDeck.StructureStyle);
        Assert.Equal(7, boatDeck.Fittings.Length);
        Assert.Equal(2, boatDeck.Fittings.Count(f=>f.kind==ShipFittingKind.Launch));
        Assert.Equal(ShipTopMaterial.Linoleum, boatDeck.EffectiveTopMaterial);
        Assert.Equal(5, ShipBoatDeck.Boats(boatDeck).Count());
        Assert.Equal(2, ShipBoatDeck.Boats(boatDeck).Count(b => b.Launch));
        Assert.Equal(2, ShipBoatDeck.Derricks(boatDeck).Count());
        var narrow = boatDeck with { HalfOutline = new OutlineStation[] { new(.1,-.5), new(.1,.5) } };
        Assert.Single(ShipBoatDeck.Boats(narrow));
        Assert.Empty(ShipBoatDeck.Derricks(narrow));
        e.Structure(s.objectId).length *= 2;
        e.Open(e.Ship);
        Assert.Equal(boatDeck.Fittings, e.StructurePart(s.objectId).Fittings);
        e.Structure(s.objectId).fittings = Array.Empty<ShipDeckFitting>();
        e.Open(e.Ship);
        Assert.Empty(e.StructurePart(s.objectId).Fittings);
    }

    [Fact]
    public void StrutRetainsItsFootAndReachWhenReopened()
    {
        var e=New();
        var deck=e.AddStructure(ShipGraphicPartKind.Deck);
        var brace=ShipDeckFitting.Create(ShipFittingKind.Strut) with
            { x=-1.2, y=1.4, z=-2, heading=15, length=2.5, height=3 };
        deck.fittings=new[]{brace};
        e.Open(e.Ship);
        var stored=Assert.Single(e.StructurePart(deck.objectId).Fittings);
        Assert.Equal(brace,stored);
        Assert.True(stored.IsValid);
        Assert.False(stored.IsBoat);
    }

    [Fact]
    public void CanvasCoverChangesOnlyRowboatDetailAndSurvivesReopen()
    {
        var e=New();
        var deck=e.AddStructure(ShipGraphicPartKind.Deckhouse);
        var covered=ShipDeckFitting.Create(ShipFittingKind.CoveredBoat) with { x=3, y=-1, heading=27 };
        deck.fittings=new[]{covered with {kind=ShipFittingKind.OpenBoat}};
        e.Open(e.Ship);
        var open=Assert.Single(e.Structure(deck.objectId).fittings);
        Assert.True(open.IsRowboat);
        Assert.NotEmpty(ShipBoatDeck.Seats(open.kind));
        open.kind=ShipFittingKind.CoveredBoat;
        e.Open(e.Ship);
        Assert.Equal(covered,Assert.Single(e.StructurePart(deck.objectId).Fittings));
        Assert.Empty(ShipBoatDeck.Seats(covered.kind));
        Assert.False(ShipDeckFitting.Create(ShipFittingKind.Launch).IsRowboat);
    }

    [Fact]
    public void MirroringFittingsReversesLateralOffsetAndHeadingWithoutSharingData()
    {
        var e=New();
        var s=e.AddStructure(ShipGraphicPartKind.Deckhouse);
        s.x=.2;
        var fitting=ShipDeckFitting.Create(ShipFittingKind.Derrick) with { x=2,y=1,heading=43 };
        s.fittings=new[]{fitting};
        e.SetStructureSymmetry(s,true);
        e.StructureChanged(s);
        var other=Assert.Single(e.StructurePartner(s).fittings);
        Assert.Equal(fitting with { x=-2, heading=-43 },other);
        Assert.NotSame(fitting,other);
    }

    [Fact]
    public void RailStopsAtWallsAndFlushDecksButContinuesUnderAnOverhang()
    {
        var layout = new ShipClassGraphicLayout();
        var roof = new ShipGraphicPart(ShipGraphicPartKind.Deck,0,0,1,.2,0,1,0) { Z=3, Height=2 };
        layout.Parts.Add(roof);
        layout.Parts.Add(roof with { Y=.2, Width=.4 }); // Adjacent, equal height.
        layout.Parts.Add(roof with { X=.2, Y=.1, Width=.2, Z=5 }); // Overlapping blocker.
        layout.Parts.Add(roof with { Z=8 });
        var spans = layout.ExposedEdge(roof,(-.5,.1),(.5,.1)).ToArray();
        Assert.Equal(2, spans.Length);
        Assert.Equal(0, spans[0].Start);
        Assert.Equal(.3, spans[0].End, 5);
        Assert.Equal(.8, spans[1].Start, 5);
        Assert.Equal(1, spans[1].End);
    }

    [Theory]
    [InlineData(-.3)]
    [InlineData(.3)]
    public void HullRailsFollowBothSidesOfSteppedAndTaperedDecks(double side)
    {
        var layout = new ShipClassGraphicLayout();
        layout.Parts.Add(new(ShipGraphicPartKind.Deck,0,0,1,1,0,1,0) {
            Z=layout.Freeboard, Height=2, HalfOutline=new OutlineStation[] {
                new(.5,-.5), new(.5,-.25), new(.1,-.25), new(.1,0), new(.5,.5)
            }
        });
        var span = Assert.Single(layout.ExposedEdge(null,(side,-.5),(side,.5)));
        Assert.Equal(.25, span.Start, 5);
        Assert.Equal(.75, span.End, 5);
    }

    [Fact]
    public void ForwardWindscreenIsOptInAndIndependentOfTheWindbreak()
    {
        var e = New();
        var s = e.AddStructure(ShipGraphicPartKind.Deck);
        s.halfOutline = new OutlineStation[] { new(.5,-.5), new(.5,.5) };
        s.roofRail = s.screenedRail = true;
        Assert.DoesNotContain("<forwardWindscreen>", YYZ.XmlUtils.ToXML(s));
        e.Open(e.Ship);
        s = e.Structure(s.objectId);
        Assert.True(e.StructurePart(s.objectId).ScreenedRail);
        Assert.False(e.StructurePart(s.objectId).ForwardWindscreen);

        s.x = .2;
        e.SetStructureSymmetry(s, true);
        s.screenedRail = false;
        s.forwardWindscreen = true;
        e.StructureChanged(s);
        e.Open(e.Ship);
        foreach (var id in new[] { s.objectId, s.mirrorId })
        {
            Assert.True(e.StructurePart(id).ForwardWindscreen);
            Assert.False(e.StructurePart(id).ScreenedRail);
        }
    }

    [Theory]
    [InlineData(ShipGraphicPartKind.Deck, ShipTopMaterial.WoodDeck)]
    [InlineData(ShipGraphicPartKind.Deckhouse, ShipTopMaterial.PaintedMetal)]
    [InlineData(ShipGraphicPartKind.Bridge, ShipTopMaterial.NonSlip)]
    public void TopMaterialIsIndependentOfWindowsAndSurvivesMirrorAndReopen(ShipGraphicPartKind kind, ShipTopMaterial automatic)
    {
        var e = New();
        var s = e.AddStructure(kind);
        s.halfOutline = new OutlineStation[] { new(.5,-.5), new(.5,.5) };
        Assert.Equal(automatic, e.StructurePart(s.objectId).EffectiveTopMaterial);
        s.windowBand = true;
        Assert.Equal(automatic, e.StructurePart(s.objectId).EffectiveTopMaterial);
        s.x = .2;
        e.SetStructureSymmetry(s, true);
        s.topMaterial = automatic == ShipTopMaterial.NonSlip ? ShipTopMaterial.WoodDeck : ShipTopMaterial.NonSlip;
        e.StructureChanged(s);
        e.Open(e.Ship);
        Assert.Equal(s.topMaterial, e.StructurePart(s.objectId).EffectiveTopMaterial);
        Assert.Equal(s.topMaterial, e.StructurePart(s.mirrorId).EffectiveTopMaterial);
    }

    [Theory]
    [InlineData(MountLocation.Forward)]
    [InlineData(MountLocation.After)]
    public void SuperfiringLinksDriveAutomaticOrderAndHeightAndSurviveDuplication(MountLocation location)
    {
        var e = New();
        var b = e.AddBattery();
        b.shellSizeInch = 12;
        var high = (GunMountRecord)e.AddMount(b, location, false);
        var low = (GunMountRecord)e.AddMount(b, location, false);
        high.superfiresOverMountId = low.objectId;
        ShipGraphicPart Part(MountRecord m) => e.StructureLayout().Parts.Single(p => p.MountRecordId == m.objectId);
        Assert.True(Math.Abs(Part(high).Y) < Math.Abs(Part(low).Y));
        Assert.True(Part(high).Z >= Part(low).Z + Part(low).Height);
        var y = location == MountLocation.Forward ? .24 : -.24;
        e.Move(high, 0, y, 1, setHeight:false);
        Assert.True(Part(high).Z >= Part(low).Z + Part(low).Height);
        e.Move(high, 0, y, 1);
        Assert.Equal(1, Part(high).Z);
        var copy = e.Duplicate("Copy").batteryRecords.Last().mountLocationRecords;
        Assert.NotEqual(low.objectId, copy[0].superfiresOverMountId);
        Assert.Equal(copy[1].objectId, copy[0].superfiresOverMountId);
        low.superfiresOverMountId = high.objectId;
        Assert.Contains(e.StructureLayout().Warnings, w => w.Contains("superfiring"));
        e.DeleteMount(low);
        Assert.Null(high.superfiresOverMountId);
    }

    [Fact]
    public void BridgeRolePreservesASteppedOutlineAndRespectsItsEmptyCorners()
    {
        var e = New();
        var s = e.AddStructure(ShipGraphicPartKind.Deckhouse);
        s.halfOutline = new OutlineStation[] { new(.5,-.5),new(.5,0),new(.1,0),new(.1,.5) };
        e.SetMainBridge(s);
        var copy = e.Duplicate("Copy");
        e.Open(copy);
        var p = e.StructurePart(e.Ship.graphicParameters.mainBridgeId);
        Assert.Equal(ShipGraphicPartKind.Deckhouse, p.Kind);
        Assert.Equal(s.halfOutline, p.HalfOutline);
        Assert.False(p.Overlaps(p.X+p.Width*.3,p.Y+p.Length*.3));
        Assert.True(p.Overlaps(p.X+p.Width*.3,p.Y+p.Length*.3,0,p.Length*.32));
        Assert.True(p.Overlaps(p.X-p.Width*.3,p.Y-p.Length*.3));
        var observer = e.StructureLayout().Observer;
        Assert.True(p.Overlaps(observer.X/(copy.beamFoot*.3048),observer.Y/(copy.lengthFoot*.3048)));
        Assert.Equal(p.Z+p.Height+1.7,observer.Z);
        Assert.False(ShipGraphicPart.ValidOutline(s.halfOutline.Reverse().ToArray()));
    }

    [Theory]
    [InlineData(MountLocation.StarboardForward,   0,   0,   0)]
    [InlineData(MountLocation.StarboardMidship,  10,  30,  75)]
    [InlineData(MountLocation.StarboardAfter,    20,  60, 150)]
    [InlineData(MountLocation.PortForward,      200, 240, 330)]
    [InlineData(MountLocation.PortMidship,      190, 210, 255)]
    [InlineData(MountLocation.PortAfter,        180, 180, 180)]
    public void SideMountDefaultsDistinguishGunsFixedMountsAndTorpedoes(
        MountLocation location, double gunStart, double torpedoStart, double fixedStart)
    {
        void Check(MountRecord mount, double start, double coverage)
        {
            mount.mountLocation = location;
            var arc = Assert.Single(mount.EffectiveArcs);
            Assert.Equal(start, arc.startDeg);
            Assert.Equal(coverage, arc.CoverageDeg);
            Assert.False(arc.isCrossDeckFire);
        }

        Check(new GunMountRecord(), gunStart, 160);
        Check(new TorpedoMountRecord { torpedoMounting = TorpedoMounting.Trainable }, torpedoStart, 120);
        Check(new GunMountRecord {
            gunMounting = GunMounting.Fixed
        }, fixedStart, 30);
    }

    [Fact]
    public void MovingFixedMountWithDefaultArcsUpdatesBothSides()
    {
        var editor = New();
        var gun = (GunMountRecord)editor.AddMount(editor.AddBattery(), MountLocation.StarboardForward, true);
        gun.gunMounting = GunMounting.Fixed;
        editor.Move(gun, .3, -.3, 5);
        Assert.Equal(150, Assert.Single(gun.EffectiveArcs).startDeg);
        Assert.Equal(180, Assert.Single(editor.Partner(gun).EffectiveArcs).startDeg);
    }

    [Fact]
    public void AutomaticDependenciesRespectOverridesAndSurviveSerialization()
    {
        var e=New();var oldLength=e.Ship.lengthFoot;
        e.SetAutomatic("beamFoot",false);e.Ship.beamFoot=77;e.Ship.displacementTons*=2;e.Changed();
        Assert.Equal(77,e.Ship.beamFoot);Assert.NotEqual(oldLength,e.Ship.lengthFoot);
        Assert.Equal(ShipClass.CalculateTargetSizeModifierFromDimensions(e.Ship.lengthFoot,77),e.Ship.targetSizeModifier);
        var reopened=new ShipClassEditing();reopened.Open(e.Ship);
        Assert.False(reopened.Automatic("beamFoot"));Assert.True(reopened.Automatic("lengthFoot"));
    }
    [Fact]
    public void OldClassesAreNotRecalculatedOnOpen()
    {
        var e=new ShipClassEditing();e.Open(new ShipClass{lengthFoot=123,damagePoint=999});e.Changed();
        Assert.Equal(123,e.Ship.lengthFoot);Assert.Equal(999,e.Ship.damagePoint);Assert.Empty(e.Ship.authoring.automaticFields);
    }
    [Fact]
    public void MachineryTablesCanBeOverriddenIndependently()
    {
        var e=New();e.SetAutomatic("engine",false);e.Ship.speedKnotsEngineRoomsLevels=new(){18,11,4};e.Ship.speedKnots=25;e.Changed();
        Assert.Equal(new double[]{18,11,4},e.Ship.speedKnotsEngineRoomsLevels);Assert.Equal(25,e.Ship.speedKnotsPropulsionShaftLevels[0]);
    }
    [Fact]
    public void ActualArmorDrivesEffectiveAndCustomEffectiveIsPreserved()
    {
        var e=New();e.Ship.armorRating.armorType=ArmorType.NotSpecified;e.Ship.armorRating.armorTypeFactor=.8;e.Ship.armorRating.mainBelt.actualInch=10;
        e.SetAutomatic("armor:MainBelt",true);Assert.Equal(8,e.Ship.armorRating.mainBelt.effectInch);
        e.SetAutomatic("armor:MainBelt",false);e.Ship.armorRating.mainBelt.effectInch=13;e.Ship.armorRating.mainBelt.actualInch=20;e.Changed();Assert.Equal(13,e.Ship.armorRating.mainBelt.effectInch);
    }
    [Fact]
    public void ExactPairsUpdateLogicalLocationArcsAndCoordinates()
    {
        var e=New();var b=e.AddBattery();var m=e.AddExactMount(b,.3,.3,5,true);var p=e.Partner(m);
        Assert.NotNull(p);Assert.Equal(MountLocation.PortForward,p.mountLocation);
        m.barrels=3;m.arcOverride=[new(){startDeg=345,CoverageDeg=60,isCrossDeckFire=true}];
        e.Move(m,.3,-.3,8);
        Assert.Equal(MountLocation.StarboardAfter,m.mountLocation);Assert.Equal(MountLocation.PortAfter,p.mountLocation);
        Assert.Equal(315,p.EffectiveArcs[0].startDeg);Assert.Equal(60,p.EffectiveArcs[0].CoverageDeg);Assert.True(p.EffectiveArcs[0].isCrossDeckFire);
        Assert.Equal(3,p.barrels);Assert.Equal(-.3,e.Graphic(p).x);Assert.Equal(8,e.Graphic(p).z);
        Assert.Equal(345,m.EffectiveArcs[0].startDeg);
    }
    [Fact]
    public void FixedMountTypeSurvivesMirroringAndReopenWithCustomArcs()
    {
        var editor=New();
        var battery=editor.AddBattery();
        battery.shellSizeInch=10;
        var gun=(GunMountRecord)editor.AddMount(battery,MountLocation.StarboardMidship,true);
        gun.gunMounting=GunMounting.Fixed;
        gun.arcOverride=[new(){startDeg=75,CoverageDeg=30}];
        editor.SyncPair(gun);

        var reopened=new ShipClassEditing();
        reopened.Open(editor.Ship);
        var guns=reopened.Ship.batteryRecords.Single().mountLocationRecords;
        Assert.Equal(2,guns.Count);
        Assert.All(guns,g=>Assert.Equal(GunMounting.Fixed,g.gunMounting));
        Assert.Equal(new double[]{75,255},guns.Select(g=>g.EffectiveArcs.Single().startDeg));
        Assert.All(guns,g=>Assert.Equal(30,g.EffectiveArcs.Single().CoverageDeg));
        var layout=ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(reopened.Ship));
        foreach(var g in guns)
            Assert.Equal(ShipGunAppearance.FixedMount,layout.Parts.Single(p=>p.MountRecordId==g.objectId).Appearance);
    }
    [Fact]
    public void ExactCenterColumnStillMirrorsOffCenterAndCenterlineCreatesOne()
    {
        var e=New();var b=e.AddBattery();var m=e.AddExactMount(b,.1,.3,4,true);Assert.NotNull(e.Partner(m));
        var center=e.AddExactMount(b,0,-.3,4,true);Assert.Null(e.Partner(center));Assert.Equal(3,b.mountLocationRecords.Count);
    }
    [Fact]
    public void CloneRemapsAllMountReferencesAndAutomaticKeys()
    {
        var e=New();var b=e.AddBattery();var m=e.AddExactMount(b,.3,.3,4,true);var copy=e.Duplicate("Copy");
        var ids=copy.batteryRecords.SelectMany(b=>b.mountLocationRecords).Select(m=>m.objectId).ToHashSet();
        Assert.NotEqual(e.Ship.objectId,copy.objectId);Assert.DoesNotContain(m.objectId,ids);
        Assert.All(copy.graphicParameters.mounts,g=>Assert.Contains(g.mountRecordId,ids));
        Assert.Contains(copy.batteryRecords[0].objectId+":penetration",copy.authoring.automaticFields);
        Assert.All(copy.authoring.mountPairs,p=>{Assert.Contains(p.first,ids);Assert.Contains(p.second,ids);});
    }
    [Fact]
    public void LegacyPairDetectionDoesNotLinkDifferentAppearanceParameters()
    {
        var e=New();var b=e.AddBattery();var m=e.AddExactMount(b,.3,.3,4,true);var p=e.Partner(m);
        e.Graphic(p).width*=2;e.Ship.authoring.mountPairs.Clear();
        var reopened=new ShipClassEditing();reopened.Open(e.Ship);Assert.Empty(reopened.Ship.authoring.mountPairs);
    }
    [Fact]
    public void DeletingPairRemovesGraphicsAndReferences()
    {
        var e=New();var b=e.AddBattery();var m=e.AddExactMount(b,.3,.3,4,true);e.DeleteMount(m,true);
        Assert.Empty(b.mountLocationRecords);Assert.Empty(e.Ship.graphicParameters.mounts);Assert.Empty(e.Ship.authoring.mountPairs);
    }
    [Fact]
    public void ExactCoordinatesScaleWithHullDimensions()
    {
        var e=New();var b=e.AddBattery();var m=e.AddExactMount(b,.25,.3,4,false);
        e.Ship.lengthFoot*=2;e.Ship.beamFoot*=2;
        var layout=ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship));
        var p=layout.Parts.Single(p=>p.MountRecordId==m.objectId);Assert.Equal(.25,p.X);Assert.Equal(.3,p.Y);
    }
    [Fact]
    public void AppearanceOverrideKeepsAutomaticPositionAndHullFreeboard()
    {
        var e=New();var b=e.AddBattery();var m=e.AddMount(b,MountLocation.Forward,false);
        var before=ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship));
        var g=e.Graphic(m,true);g.appearance=ShipGunAppearance.Turret;g.y=-.4;
        Assert.True(g.automaticPosition);
        var after=ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(e.Ship));
        Assert.Equal(before.Freeboard,after.Freeboard);
        var p=after.Parts.Single(p=>p.MountRecordId==m.objectId);Assert.NotEqual(g.y,p.Y);
    }
    [Fact]
    public void RebuiltRussoJapaneseLayoutsHaveShapedHullsAndUsableBridgeDecks()
    {
        var file = new ShipClassFile(Path.Combine(AppContext.BaseDirectory, "TestData", "ShipClasses.xml"));
        string[] names = {
            "Asama", "Azuma", "Idzumo", "Yakumo", "Fuji", "Fuji (1902)", "Mikasa", "Chin Yen (1896)",
            "Borodino", "Tsessarevitch", "Peresviet", "Peresviet (1905)", "Rurik",
            "Harusame", "Shirakumo", "Murakumo"
        };
        foreach (var name in names)
        {
            var ship = file.Classes.Single(s => s.name.english == name);
            var g = ship.graphicParameters;
            Assert.True(g?.replaceStructures == true, name);
            Assert.NotEmpty(g.hullHalfOutline);
            var layout = ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(ship));
            Assert.Empty(layout.Warnings);
            var bridge = Assert.Single(layout.Parts, p => p.StructureId == g.mainBridgeId);
            Assert.Equal(ShipGraphicPartKind.Deck, bridge.Kind);
            Assert.NotEmpty(bridge.HalfOutline);
            Assert.Equal(bridge.Z + bridge.Height + 1.7, layout.Observer.Z, 5);
            Assert.All(layout.Parts.Where(p => p.Kind == ShipGraphicPartKind.Gun),
                p => Assert.True(p.AuthoredRestAngle, name));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MikasaAutomaticCasematesStraddleBothHullSidesBelowDeck(bool keepAppearanceOverrides)
    {
        var file=new ShipClassFile(Path.Combine(AppContext.BaseDirectory,"TestData","ShipClasses.xml"));
        var ship=file.Classes.Single(s=>s.name.english=="Mikasa");
        var overrides=ship.graphicParameters.mounts;
        var authored=ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(ship));
        var authoredGuns=authored.Parts.Where(p=>p.Kind==ShipGraphicPartKind.Gun).ToDictionary(p=>p.MountRecordId);
        var battery=authoredGuns.Values.Where(p=>p.Appearance==ShipGunAppearance.Casemate).ToList();
        Assert.Equal(4,battery.Count(p=>p.Z>authored.Freeboard));
        Assert.Equal(10,battery.Count(p=>p.Z+p.Height<authored.Freeboard));
        if(keepAppearanceOverrides)
        {
            foreach(var mount in overrides.Where(m=>m.appearance==ShipGunAppearance.Casemate))
            {
                mount.automaticPosition=true;
                mount.heightMode=GunHeightMode.Automatic;
            }
        }
        else
            overrides.RemoveAll(m=>m.appearance==ShipGunAppearance.Casemate);

        var layout=ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(ship));
        var casemates=layout.Parts.Where(p=>p.Kind==ShipGraphicPartKind.Gun && p.Appearance==ShipGunAppearance.Casemate).ToList();
        Assert.Equal(7,casemates.Count(p=>p.X>0));
        Assert.Equal(7,casemates.Count(p=>p.X<0));
        var side=layout.Hull.Where(v=>v.X>=0).OrderBy(v=>v.Y).ToList();
        foreach(var gun in casemates)
        {
            Assert.True(gun.Z>0 && gun.Z+gun.Height<layout.Freeboard);
            var depth=(layout.Freeboard-gun.Z-gun.Height/2)/(layout.Freeboard-ShipGraphicLayoutBuilder.HullBottomZ);
            var y=gun.Y/(1-depth*(1-ShipGraphicLayoutBuilder.HullBottomLengthScale));
            var a=side.Last(v=>v.Y<=y);
            var b=side.First(v=>v.Y>y);
            var x=(a.X+(b.X-a.X)*(y-a.Y)/(b.Y-a.Y))*(1-depth*(1-ShipGraphicLayoutBuilder.HullBottomBeamScale));
            Assert.InRange(x,Math.Abs(gun.X),Math.Abs(gun.X)+gun.Width/2);
            var pivot=gun.X+gun.GunPivotOffset.X/(ship.beamFoot*.3048);
            Assert.InRange(Math.Sign(gun.X)*pivot,x,Math.Abs(gun.X)+gun.Width/2);
            Assert.Equal(gun.ExposedBarrelLength,gun.BarrelStart+gun.BarrelLength-gun.BarrelFace,8);
        }
        foreach(var mount in overrides.Where(m=>!m.automaticPosition))
        {
            var gun=layout.Parts.Single(p=>p.MountRecordId==mount.mountRecordId);
            var previous=authoredGuns[mount.mountRecordId];
            Assert.Equal((mount.x,mount.y,previous.Z),(gun.X,gun.Y,gun.Z));
        }
    }
    [Fact]
    public void FittedTableCoversRangeAndCapsRatePerTwoMinutes()
    {
        var b=new BatteryRecord{shellSizeInch=6,shellWeightPounds=100,rangeYards=11000,maxRateOfFireShootPerMin=4};var rows=FittedPenetration.Calculate(b);
        Assert.Equal(12000,rows.Last().distanceYards);Assert.Equal(6,rows.Count);
        Assert.All(rows,r=>{Assert.InRange(r.rateOfFire,0,8);Assert.True(double.IsFinite(r.verticalPenetrationInchs));Assert.True(double.IsFinite(r.horizontalPenetrationInchs));});
    }
    [Fact]
    public void CoreFittedTableRetainsItsExistingCalibration()
    {
        Assert.Equal(typeof(BatteryRecord).Assembly,typeof(FittedPenetration).Assembly);
        var b=new BatteryRecord{shellSizeInch=12,shellWeightPounds=850,rangeYards=18000,maxRateOfFireShootPerMin=2};
        var rows=FittedPenetration.Calculate(b);
        Assert.Equal(new double[]{18.5,13.2,9.9,7.9,6.6,5.8,5.4,5.6},rows.Select(r=>r.verticalPenetrationInchs));
        Assert.Equal(new double[]{.4,.6,.8,1.1,1.5,1.9,2.6,3.4},rows.Select(r=>r.horizontalPenetrationInchs));
        Assert.Equal(new double[]{4,4,4,3.9,3.3,2.9,2.4,2.1},rows.Select(r=>r.rateOfFire));
    }
    [Fact]
    public void OptionalBallisticsPreservesCustomDamageAndItsOwnCalculationInputs()
    {
        var e=New();var b=e.AddBattery();e.SetAutomatic(ShipClassEditing.Key(b,"damage"),false);b.damageRating=99;
        var result=new BatteryCalculation(new BallisticSample{ProjectileDiameter=8,ProjectileWeight=200,MaxRange=12000},12,
            new[]{new PenetrationTableRecord{distanceYards=12000,verticalPenetrationInchs=5}},Array.Empty<YYZ.Ballistic.McCoyPlusFacehardM79Row>(),Array.Empty<string>());
        e.ApplyBallistics(b,result);
        Assert.Equal(99,b.damageRating);Assert.False(e.Automatic(ShipClassEditing.Key(b,"penetration")));
        Assert.Equal(8,b.shellSizeInch);Assert.Single(b.penetrationTableRecords);Assert.Equal(200,b.metaInfoMcCoyOkun.ballisticSample.ProjectileWeight);
    }
    [Fact]
    public void FileSavePreservesOtherEntriesAndDetectsExternalChanges()
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".xml");var e=New();var other=e.Duplicate("Other");
        File.WriteAllText(path,YYZ.XmlUtils.ToXML(new List<ShipClass>{e.Ship,other}));
        try
        {
            var store=new ShipClassFile(path);e.Ship.name.english="Edited";store.Save(e.Ship);
            Assert.Equal(2,store.Classes.Count);Assert.Equal("Other",store.Classes.Single(s=>s.objectId==other.objectId).name.english);
            Assert.Equal("Edited",new ShipClassFile(path).Classes.Single(s=>s.objectId==e.Ship.objectId).name.english);
            File.AppendAllText(path," ");Assert.Throws<InvalidOperationException>(()=>store.Save(e.Ship));
        }
        finally{File.Delete(path);if(File.Exists(path+".bak"))File.Delete(path+".bak");}
    }
}
