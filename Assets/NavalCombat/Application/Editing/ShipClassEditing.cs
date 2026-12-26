using NavalCombatCore;
using CoreUtils;
using YYZ;
using System.Xml.Linq;

namespace NavalCombat.Application.Editing;

public sealed partial class ShipClassEditing
{
    static string L(string key,params object[] args)=>ServiceLocator.Get<ILocalizeService>().Get("Shipyard."+key,args);
    public ShipClass Ship { get; private set; }
    public bool Dirty { get; private set; }
    string reviewedAppearance;
    string AppearanceSnapshot()
    {
        var input = ShipClassPlaceholderRenderAdapter.CreateRenderInput(Ship);
        input.name = "";
        return XmlUtils.ToXML(input);
    }
    public void SetAppearanceReviewed(bool reviewed)
    {
        if (reviewed && Ship.AppearanceStatus == AppearanceReviewStatus.Procedural) return;
        Ship.appearanceReviewedAtUtc = reviewed ? DateTime.UtcNow : null;
        reviewedAppearance = reviewed ? AppearanceSnapshot() : null;
        Dirty = true;
    }
    public List<string> CalculationIssues {get;} = new();
    public static string Id() => Guid.NewGuid().ToString("N");
    public static T Copy<T>(T value) => XmlUtils.FromXML<T>(XmlUtils.ToXML(value));
    public static string Key(BatteryRecord battery, string field) => battery.objectId + ":" + field;
    public bool Automatic(string key) => Ship.authoring.automaticFields.Contains(key);
    public void SetAutomatic(string key, bool automatic)
    {
        Ship.authoring.automaticFields.Remove(key);
        if (automatic) Ship.authoring.automaticFields.Add(key);
        Changed();
    }
    public void Open(ShipClass ship)
    {
        CalculationIssues.Clear();
        Ship = Copy(ship);
        Ship.authoring ??= new();
        Ship.objectId = string.IsNullOrEmpty(Ship.objectId) ? Id() : Ship.objectId;
        foreach (var b in Ship.batteryRecords)
        {
            if (string.IsNullOrEmpty(b.objectId)) b.objectId=Id();
            foreach (var m in b.mountLocationRecords) if(string.IsNullOrEmpty(m.objectId)) m.objectId=Id();
        }
        foreach (var m in Ship.torpedoSector.mountLocationRecords) if(string.IsNullOrEmpty(m.objectId))m.objectId=Id();
        EnsureStructureIds();
        ExpandLegacyFittings();
        InferPairs();
        reviewedAppearance = Ship.appearanceReviewedAtUtc.HasValue ? AppearanceSnapshot() : null;
        Dirty=false;
    }
    public void New()
    {
        Open(new ShipClass { objectId=Id(), name=new() {english="New class"}, type=ShipType.Battleship,
            referenceYear=1900, displacementTons=10000,speedKnots=18,
            armorRating=new(){armorType=ArmorType.NotSpecified,armorTypeFactor=1} });
        Ship.authoring.automaticFields.AddRange(new[]{"lengthFoot","beamFoot","draftFoot","complementMen","damagePoint","damageControlRatingUnmodified","targetSizeModifier","engine","propulsion","boiler","acceleration"});
        foreach(ArmorLocation loc in Enum.GetValues(typeof(ArmorLocation))) if(loc!=ArmorLocation.Ineffective)Ship.authoring.automaticFields.Add("armor:"+loc);
        Ship.InferTurnRate();
        Changed();
    }
    public void Changed()
    {
        Dirty=true;
        Recalculate();
        if (reviewedAppearance != null && AppearanceSnapshot() != reviewedAppearance)
            SetAppearanceReviewed(false);
    }
    public void SetAppearanceDocumentation(string source, string notes)
    {
        source ??= "";
        notes ??= "";
        var g = Ship.graphicParameters;
        if ((g?.source ?? "") == source && (g?.notes ?? "") == notes) return;
        g = Ship.graphicParameters ??= Ship.AutomaticHull();
        g.source = source;
        g.notes = notes;
        if (source.Length == 0 && notes.Length == 0 && !Ship.HasGraphicOverrides())
            Ship.graphicParameters = null;
        // The render input includes the citations. Editing them does not change the reviewed geometry.
        if (reviewedAppearance != null) reviewedAppearance = AppearanceSnapshot();
        Dirty = true;
    }
    public void Saved() => Dirty=false;
    public void ApplyBallistics(BatteryRecord battery,BatteryCalculation result)
    {
        double damage=battery.damageRating;
        Ship.authoring.automaticFields.Remove(Key(battery,"penetration"));
        BatteryPenetration.Apply(battery,result);
        if(!Automatic(Key(battery,"damage")))battery.damageRating=damage;
        Changed();
    }
    public void Recalculate()
    {
        CalculationIssues.Clear();
        var s=Ship;
        if(Automatic("lengthFoot")) s.lengthFoot=ShipClass.CalculateLengthFootFromDisplacementAndType(s.displacementTons,s.type);
        if(Automatic("beamFoot")) s.beamFoot=ShipClass.CalculateBeamFootFromDisplacementAndType(s.displacementTons,s.type);
        if(Automatic("draftFoot")) s.draftFoot=ShipClass.CalculateDraftFootFromDisplacementAndType(s.displacementTons,s.type);
        if(Automatic("complementMen"))s.complementMen=ShipClass.CalculateComplementMenFromDisplacementAndType(s.displacementTons,s.type);
        if(Automatic("damagePoint"))s.damagePoint=ShipClass.CalculateDamagePointFromDisplacement(s.displacementTons);
        if(Automatic("damageControlRatingUnmodified"))s.damageControlRatingUnmodified=ShipClass.CalculateDamageControlRatingFromDisplacement(s.displacementTons);
        if(Automatic("targetSizeModifier"))s.targetSizeModifier=ShipClass.CalculateTargetSizeModifierFromDimensions(s.lengthFoot,s.beamFoot);
        if(Automatic("acceleration"))s.InferSpeedIncreaseRecord();
        if(new[]{"engine","propulsion","boiler"}.Any(Automatic))
        {
            var engine=s.speedKnotsEngineRoomsLevels;var prop=s.speedKnotsPropulsionShaftLevels;var boiler=s.speedKnotsBoilerRooms;
            s.InferMachineryHitSpeedLimits();
            if(!Automatic("engine"))s.speedKnotsEngineRoomsLevels=engine;
            if(!Automatic("propulsion"))s.speedKnotsPropulsionShaftLevels=prop;
            if(!Automatic("boiler"))s.speedKnotsBoilerRooms=boiler;
        }
        var armor=Copy(s.armorRating);armor.TrySetFactorAndEffectInch();
        s.armorRating.armorTypeFactor=armor.armorTypeFactor;
        foreach(ArmorLocation loc in Enum.GetValues(typeof(ArmorLocation)))
            if(loc!=ArmorLocation.Ineffective && Automatic("armor:"+loc))s.armorRating.GetRecord(loc).effectInch=Math.Round(s.armorRating.GetRecord(loc).actualInch*armor.armorTypeFactor,1);
        foreach(var b in s.batteryRecords)
        {
            if(Automatic(Key(b,"damage")))b.UpdateDamageRatingDefault();
            if(Automatic(Key(b,"fireControl")) && !FireControlTables.SyncFireControlTableFromFireControlCode(b))CalculationIssues.Add(L("FireControlUnavailable",b.name.GetShortName()));
            if(Automatic(Key(b,"penetration")))b.penetrationTableRecords=FittedPenetration.Calculate(b);
        }
    }
    public BatteryRecord AddBattery()
    {
        var b=new BatteryRecord {objectId=Id(),name=new(){english="New battery"},shellSizeInch=6,shellWeightPounds=100,rangeYards=10000,maxRateOfFireShootPerMin=4,ammunitionCapacity=200,fireControlPositions=1};
        b.fireControlType.code=FCSCode.Q;b.fireControlType.SyncStatesByCode();
        Ship.batteryRecords.Add(b);
        foreach(var f in new[]{"damage","fireControl","penetration"})Ship.authoring.automaticFields.Add(Key(b,f));
        Changed();return b;
    }
    public void DeleteBattery(BatteryRecord battery)
    {
        foreach(var m in battery.mountLocationRecords.ToArray())DeleteMount(m);
        Ship.batteryRecords.Remove(battery);
        Ship.authoring.automaticFields.RemoveAll(k=>k.StartsWith(battery.objectId+":"));
        Changed();
    }
    public IEnumerable<MountRecord> Mounts => Ship.batteryRecords.SelectMany(b=>b.mountLocationRecords.Cast<MountRecord>()).Concat(Ship.torpedoSector.mountLocationRecords);
    public BatteryRecord Battery(MountRecord mount) => Ship.batteryRecords.FirstOrDefault(b=>b.mountLocationRecords.Contains(mount));
    public static MountLocation Location(double x,double y)
    {
        int column=x < -1d/6?0:x>1d/6?2:1;
        int row=y>1d/6?0:y< -1d/6?2:1;
        return (MountLocation)(1+row*3+column);
    }
    public static MountLocation Mirror(MountLocation location)
    {
        int n=(int)location-1;return n<0?location:(MountLocation)(1+n/3*3+2-n%3);
    }
    public MountRecord AddMount(BatteryRecord battery,MountLocation location,bool symmetric)
    {
        MountRecord m=battery!=null?new GunMountRecord():new TorpedoMountRecord();
        m.objectId=Id();m.mountLocation=location;
        if(battery!=null)battery.mountLocationRecords.Add((GunMountRecord)m);else Ship.torpedoSector.mountLocationRecords.Add((TorpedoMountRecord)m);
        if(symmetric && Mirror(location)!=location)
        {
            var other=AddMount(battery,Mirror(location),false);
            Ship.authoring.mountPairs.Add(new(){first=m.objectId,second=other.objectId});
            SyncPair(m);
        }
        Changed();return m;
    }
    public MountRecord Partner(MountRecord mount)
    {
        var pair=Ship.authoring.mountPairs.FirstOrDefault(p=>p.first==mount.objectId||p.second==mount.objectId);
        return pair==null?null:Mounts.FirstOrDefault(m=>m.objectId==(pair.first==mount.objectId?pair.second:pair.first));
    }
    public MountRecord AddExactMount(BatteryRecord battery,double x,double y,double z,bool symmetric)
    {
        var m=AddMount(battery,Location(x,y),false);
        if(symmetric && Math.Abs(x)>.0001)
        {
            var other=AddMount(battery,Location(-x,y),false);
            Ship.authoring.mountPairs.Add(new(){first=m.objectId,second=other.objectId});
        }
        Move(m,x,y,z);return m;
    }
    public ShipGraphicMountOverride Graphic(MountRecord mount,bool create=false)
    {
        var b=Battery(mount);if(b==null)return null;
        var found=Ship.graphicParameters?.mounts.FirstOrDefault(g=>g.batteryId==b.objectId && g.mountRecordId==mount.objectId);
        if(found!=null || !create)return found;
        var layout=ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(Ship));
        var part=layout.Parts.First(p=>p.MountRecordId==mount.objectId);
        Ship.graphicParameters??=Ship.AutomaticHull();
        found=new(){batteryId=b.objectId,mountRecordId=mount.objectId,x=part.X,y=part.Y,z=part.Z,width=part.Width,length=part.Length,height=part.Height,
            appearance=part.Appearance,restAngle=part.RestAngle,barbetteDiameter=part.BarbetteDiameter,automaticPosition=true};
        Ship.graphicParameters.mounts.Add(found);return found;
    }
    public void Move(MountRecord mount,double x,double y,double z, bool setHeight=true)
    {
        x=Math.Clamp(x,-.5,.5);y=Math.Clamp(y,-.5,.5);
        var loc=Location(x,y);
        mount.mountLocation=loc;
        if(mount is TorpedoMountRecord t){t.torpedoGraphic.customPosition=true;t.torpedoGraphic.x=x;t.torpedoGraphic.y=y;t.torpedoGraphic.z=z;}
        else
        {
            var g=Graphic(mount,true);
            g.heightMode=!setHeight&&g.AutomaticHeight?GunHeightMode.Automatic:GunHeightMode.Manual;
            g.automaticPosition=false;g.x=x;g.y=y;g.z=z;
        }
        SyncPair(mount);Changed();
    }
    static bool ArcsEqual(IReadOnlyList<MountArcRecord> a,IReadOnlyList<MountArcRecord> b) => a.Count==b.Count && a.Zip(b,(x,y)=>Math.Abs(x.startDeg-y.startDeg)<.001 && Math.Abs(x.CoverageDeg-y.CoverageDeg)<.001 && x.isCrossDeckFire==y.isCrossDeckFire).All(v=>v);
    public void SyncPair(MountRecord mount)
    {
        var p=Partner(mount);if(p==null)return;
        p.barrels=mount.barrels;p.mountLocation=Mirror(mount.mountLocation);
        if(mount is GunMountRecord gun && p is GunMountRecord partnerGun) partnerGun.gunMounting=gun.gunMounting;
        p.arcOverride=mount.arcOverride?.Select(a=>new MountArcRecord {startDeg=(720-a.startDeg-a.CoverageDeg)%360,CoverageDeg=a.CoverageDeg,isCrossDeckFire=a.isCrossDeckFire}).ToArray();
        if(mount is TorpedoMountRecord t && p is TorpedoMountRecord pt)
        {pt.torpedoMounting=t.torpedoMounting;pt.reloadLimit=t.reloadLimit;pt.torpedoGraphic=Copy(t.torpedoGraphic);pt.torpedoGraphic.x*=-1;pt.torpedoGraphic.stowedAngle=(360-t.torpedoGraphic.stowedAngle)%360;}
        else
        {
            var g=Graphic(mount);var pg=Graphic(p);
            if(pg!=null)Ship.graphicParameters.mounts.Remove(pg);
            if(g!=null){pg=Copy(g);pg.mountRecordId=p.objectId;pg.x=-g.x;pg.restAngle=(360-g.restAngle)%360;Ship.graphicParameters.mounts.Add(pg);}
        }
    }
    public void DeleteMount(MountRecord mount,bool paired=false)
    {
        var partner=Partner(mount);
        foreach(var g in Mounts.OfType<GunMountRecord>().Where(g=>g.superfiresOverMountId==mount.objectId))
            g.superfiresOverMountId=null;
        Battery(mount)?.mountLocationRecords.Remove(mount as GunMountRecord);
        if(mount is TorpedoMountRecord t)Ship.torpedoSector.mountLocationRecords.Remove(t);
        Ship.graphicParameters?.mounts.RemoveAll(g=>g.mountRecordId==mount.objectId);
        Ship.authoring.mountPairs.RemoveAll(p=>p.first==mount.objectId||p.second==mount.objectId);
        if(paired && partner!=null)DeleteMount(partner);
        Changed();
    }
    void InferPairs()
    {
        foreach(var m in Mounts.ToArray())
        {
            if(Partner(m)!=null || Mirror(m.mountLocation)==m.mountLocation)continue;
            var b=Battery(m);
            var mirrored=m.EffectiveArcs.Select(a=>new MountArcRecord {startDeg=(720-a.startDeg-a.CoverageDeg)%360,CoverageDeg=a.CoverageDeg,isCrossDeckFire=a.isCrossDeckFire}).ToArray();
            var matches=Mounts.Where(p=>p!=m && Partner(p)==null && Battery(p)==b && p.GetType()==m.GetType() && p.mountLocation==Mirror(m.mountLocation) && p.barrels==m.barrels && (p.arcOverride==null)==(m.arcOverride==null) && ArcsEqual(p.EffectiveArcs,mirrored)).ToArray();
            if(matches.Length!=1)continue;
            var match=matches[0];
            if(m is GunMountRecord gun && match is GunMountRecord otherGun && gun.gunMounting!=otherGun.gunMounting)continue;
            // Ambiguous duplicate mounts on either side are left unpaired.
            if(Mounts.Count(p=>Battery(p)==b && p.mountLocation==m.mountLocation && p.barrels==m.barrels && ArcsEqual(p.EffectiveArcs,m.EffectiveArcs))!=1)continue;
            var g=Graphic(m);var other=Graphic(match);
            if((g==null)!=(other==null))continue;
            if(g!=null)
            {
                var expected=Copy(g);expected.mountRecordId=other.mountRecordId;expected.x=-g.x;expected.restAngle=ShipGraphicLayoutBuilder.Normalize(-g.restAngle);
                var actual=Copy(other);actual.restAngle=ShipGraphicLayoutBuilder.Normalize(actual.restAngle);
                if(!SameFields(expected,actual))continue;
            }
            if(m is TorpedoMountRecord t && match is TorpedoMountRecord q)
            {
                if(t.torpedoMounting!=q.torpedoMounting || t.reloadLimit!=q.reloadLimit)continue;
                var expected=Copy(t.torpedoGraphic);expected.x=-expected.x;expected.stowedAngle=ShipGraphicLayoutBuilder.Normalize(-expected.stowedAngle);
                var actual=Copy(q.torpedoGraphic);actual.stowedAngle=ShipGraphicLayoutBuilder.Normalize(actual.stowedAngle);
                if(!SameFields(expected,actual))continue;
            }
            Ship.authoring.mountPairs.Add(new(){first=m.objectId,second=match.objectId});
        }
    }
    static bool SameFields<T>(T a,T b)=>typeof(T).GetFields().All(f=>f.GetValue(a) is double d && f.GetValue(b) is double other?Math.Abs(d-other)<.001:Equals(f.GetValue(a),f.GetValue(b)));
    public ShipClass Duplicate(string name)
    {
        var copy=Copy(Ship);var map=new Dictionary<string,string>();
        void Map(IObjectIdLabeled x){var id=Id();map[x.objectId]=id;x.objectId=id;}
        Map(copy);foreach(var b in copy.batteryRecords){Map(b);foreach(var m in b.mountLocationRecords)Map(m);}foreach(var t in copy.torpedoSector.mountLocationRecords)Map(t);
        foreach(var g in copy.batteryRecords.SelectMany(b=>b.mountLocationRecords))
            if(!string.IsNullOrEmpty(g.superfiresOverMountId))
                g.superfiresOverMountId=map.GetValueOrDefault(g.superfiresOverMountId);
        RemapStructureIds(copy);
        copy.name.english=name;
        copy.appearanceReviewedAtUtc=null;
        foreach(var g in copy.graphicParameters?.mounts ?? new()) {g.batteryId=map.GetValueOrDefault(g.batteryId,g.batteryId);g.mountRecordId=map.GetValueOrDefault(g.mountRecordId,g.mountRecordId);}
        foreach(var p in copy.authoring.mountPairs){p.first=map.GetValueOrDefault(p.first,p.first);p.second=map.GetValueOrDefault(p.second,p.second);}
        copy.authoring.automaticFields=copy.authoring.automaticFields.Select(k=>{int i=k.IndexOf(':');return i>0 && map.TryGetValue(k.Substring(0,i),out var id)?id+k.Substring(i):k;}).ToList();
        return copy;
    }
    public List<string> Validate()
    {
        var errors=new List<string>(CalculationIssues);var s=Ship;
        void Positive(string name,double v){if(!double.IsFinite(v)||v<=0)errors.Add(L("PositiveRequired",L(name)));}
        if(string.IsNullOrWhiteSpace(s.name.english))errors.Add(L("EnglishNameRequired"));
        Positive("Displacement",s.displacementTons);Positive("Length",s.lengthFoot);Positive("Beam",s.beamFoot);Positive("Draft",s.draftFoot);
        foreach(var b in s.batteryRecords){Positive("Caliber",b.shellSizeInch);Positive("ShellWeight",b.shellWeightPounds);Positive("Range",b.rangeYards);if(b.rangeYards>36000 && Automatic(Key(b,"penetration")))errors.Add(L("FitRangeLimit"));}
        foreach(var m in Mounts){if(m.barrels<1)errors.Add(L("BarrelsRequired"));if(m.EffectiveArcs.Count==0 || m.EffectiveArcs.Any(a=>!double.IsFinite(a.startDeg)||!double.IsFinite(a.CoverageDeg)||a.CoverageDeg<=0||a.CoverageDeg>360))errors.Add(L("InvalidArcs"));}
        return errors;
    }
}

public sealed class ShipClassFile
{
    readonly string path;
    string original;
    public List<ShipClass> Classes {get;private set;} = new();
    public ShipClassFile(string path){this.path=path;Reload();}
    public void Reload(){original=File.ReadAllText(path);Classes=XmlUtils.FromXML<List<ShipClass>>(original);}
    public void Save(ShipClass ship)
    {
        if(File.ReadAllText(path)!=original)throw new InvalidOperationException(ServiceLocator.Get<ILocalizeService>().Get("Shipyard.FileConflict"));
        var doc=XDocument.Parse(original);
        var old=doc.Root.Elements().FirstOrDefault(e=>(string)e.Element("objectId")==ship.objectId);
        var node=XDocument.Parse(XmlUtils.ToXML(ship)).Root;
        if(old==null)doc.Root.Add(node);else old.ReplaceWith(node);
        var text=doc.ToString();var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,text);File.Replace(temp,path,path+".bak");}
        finally{if(File.Exists(temp))File.Delete(temp);}
        Reload();
    }
}
