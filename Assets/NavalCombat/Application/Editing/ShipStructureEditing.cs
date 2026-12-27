using NavalCombatCore;

namespace NavalCombat.Application.Editing;

public sealed partial class ShipClassEditing
{
    public bool CustomStructures => Ship.graphicParameters?.replaceStructures==true;
    public ShipClassGraphicLayout StructureLayout() => ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(Ship));
    public ShipGraphicStructure Structure(string id) => Ship.graphicParameters?.structures.FirstOrDefault(s=>s.objectId==id);
    public ShipGraphicPart StructurePart(string id) => string.IsNullOrEmpty(id)?null:StructureLayout().Parts.FirstOrDefault(p=>ShipGraphicLayoutBuilder.IsStructure(p.Kind)&&p.StructureId==id);
    void EnsureStructureIds()
    {
        var used=new HashSet<string>();
        foreach(var s in Ship.graphicParameters?.structures??new())
        {if(string.IsNullOrEmpty(s.objectId)||!used.Add(s.objectId)){s.objectId=Id();used.Add(s.objectId);}s.name??=new(){english=""};}
    }
    void ExpandLegacyFittings()
    {
        var legacy=Ship.graphicParameters?.structures.Where(s=>ShipFittingPresets.IsPreset(s.style)).ToArray();
        if(legacy==null || legacy.Length==0)return;
        var layout=StructureLayout();
        foreach(var s in legacy)
        {
            var part=layout.Parts.FirstOrDefault(p=>p.StructureId==s.objectId);
            if(part==null)continue;
            s.fittings??=part.Fittings;
            s.style=ShipStructureStyle.Standard;
        }
    }
    public ShipDeckFitting[] GenerateFittings(ShipGraphicStructure s,ShipStructureStyle preset)
    {
        var layout=StructureLayout();
        var roof=layout.Parts.First(p=>p.StructureId==s.objectId);
        var dims=ShipGraphicLayoutBuilder.Dimensions(ShipClassPlaceholderRenderAdapter.CreateRenderInput(Ship));
        return ShipFittingPresets.Generate(preset,roof,layout,dims.Length,dims.Beam).Where(f=>f.IsValid).ToArray();
    }
    static void RemapStructureIds(ShipClass ship)
    {
        if(ship.graphicParameters==null)return;
        var map=new Dictionary<string,string>();
        foreach(var s in ship.graphicParameters.structures){var id=Id();if(!string.IsNullOrEmpty(s.objectId))map[s.objectId]=id;s.objectId=id;}
        foreach(var s in ship.graphicParameters.structures){s.parentId=map.GetValueOrDefault(s.parentId??"","");s.mirrorId=map.GetValueOrDefault(s.mirrorId??"","");}
        ship.graphicParameters.mainBridgeId=map.GetValueOrDefault(ship.graphicParameters.mainBridgeId??"","");
    }
    public void CustomizeStructures()
    {
        if(CustomStructures)return;
        var layout=StructureLayout();
        var old=Ship.graphicParameters?.structures.ToDictionary(s=>s.objectId)??new();
        var parts=layout.Parts.Where(p=>ShipGraphicLayoutBuilder.IsStructure(p.Kind)).ToArray();
        var ids=parts.ToDictionary(p=>p.StructureId,p=>old.ContainsKey(p.StructureId)?p.StructureId:Id());
        var structures=new List<ShipGraphicStructure>();
        foreach(var p in parts)
        {
            if(old.TryGetValue(p.StructureId,out var existing)){structures.Add(Copy(existing));continue;}
            var generated=Copy(p.SourceStructure);
            generated.objectId=ids[p.StructureId];
            if(!string.IsNullOrEmpty(generated.parentId))generated.parentId=ids[generated.parentId];
            structures.Add(generated);
        }
        Ship.graphicParameters??=Ship.AutomaticHull();
        Ship.graphicParameters.structures=structures;Ship.graphicParameters.replaceStructures=true;
        Ship.graphicParameters.mainBridgeId=ids.GetValueOrDefault(layout.MainBridgeId,"");
        Changed();
    }
    public void SetLayoutTemplate(ShipLayoutTemplate template)
    {
        if(CustomStructures || Ship.type==ShipType.LandBattery || !Enum.IsDefined(typeof(ShipLayoutTemplate),template) ||
            template==(Ship.graphicParameters?.layoutTemplate??ShipLayoutTemplate.Automatic))return;
        var g=Ship.graphicParameters??=Ship.AutomaticHull();
        g.layoutTemplate=template;
        RemoveEmptyAppearance(g);
        Changed();
    }
    void RemoveEmptyAppearance(ShipGraphicParameters g)
    {
        if(!Ship.HasGraphicOverrides() && string.IsNullOrEmpty(g.source) && string.IsNullOrEmpty(g.notes))
            Ship.graphicParameters=null;
    }
    public void ResetStructures()
    {
        if(Ship.graphicParameters==null)return;
        var g=Ship.graphicParameters;
        g.structures.Clear();g.mainBridgeId="";g.replaceStructures=false;
        RemoveEmptyAppearance(g);
        Changed();
    }
    public ShipGraphicStructure AddStructure(ShipGraphicPartKind kind)
    {
        if(!ShipGraphicLayoutBuilder.IsStructure(kind))throw new ArgumentException(nameof(kind));
        CustomizeStructures();
        var s=new ShipGraphicStructure{objectId=Id(),kind=kind,attachedToDeck=true,z=0};
        switch(kind)
        {
            case ShipGraphicPartKind.Bridge:s.width=.45;s.length=.05;s.height=3;s.y=.22;break;
            case ShipGraphicPartKind.Funnel:s.width=.16;s.length=.035;s.height=7;break;
            case ShipGraphicPartKind.Mast:s.width=.025;s.length=.004;s.height=20;break;
            case ShipGraphicPartKind.Deck:s.width=1;s.length=.2;s.height=2;s.y=.35;break;
        }
        Ship.graphicParameters.structures.Add(s);
        if(kind==ShipGraphicPartKind.Bridge&&string.IsNullOrEmpty(Ship.graphicParameters.mainBridgeId))Ship.graphicParameters.mainBridgeId=s.objectId;
        Changed();return s;
    }
    public ShipGraphicStructure DuplicateStructure(ShipGraphicStructure source)
    {
        var copy=Copy(source);copy.objectId=Id();copy.mirrorId="";copy.y+=.05;
        Ship.graphicParameters.structures.Add(copy);Changed();return copy;
    }
    public ShipGraphicStructure StructurePartner(ShipGraphicStructure s) => string.IsNullOrEmpty(s.mirrorId)?null:Structure(s.mirrorId);
    public bool CanAttachStructure(ShipGraphicStructure s,ShipGraphicStructure parent)
    {
        if(parent==null)return true;
        if(parent.kind is not (ShipGraphicPartKind.Deck or ShipGraphicPartKind.Deckhouse)
            && !(parent.kind==ShipGraphicPartKind.Mast && s.kind==ShipGraphicPartKind.Deck))return false;
        var visited=new HashSet<string>();
        for(var p=parent;p!=null;p=Structure(p.parentId))
            if(p==s||p.objectId==s.mirrorId||!visited.Add(p.objectId))return false;
        return true;
    }
    public void AttachStructure(ShipGraphicStructure s,ShipGraphicStructure parent,bool toDeck=true)
    {
        if(!CanAttachStructure(s,parent))throw new ArgumentException("Invalid structure attachment");
        var part=StructurePart(s.objectId);s.parentId=parent?.objectId??"";s.attachedToDeck=toDeck;
        SetStructureWorld(s,part.X,part.Y,part.Z);StructureChanged(s);
    }
    void SetStructureWorld(ShipGraphicStructure s,double x,double y,double z)
    {
        var layout=StructureLayout();
        var parent=string.IsNullOrEmpty(s.parentId)?null:layout.Parts.FirstOrDefault(p=>ShipGraphicLayoutBuilder.IsStructure(p.Kind)&&p.StructureId==s.parentId);
        s.x=x-(parent?.X??0);s.y=y-(parent?.Y??0);s.z=z-(parent!=null?parent.Z+parent.Height:s.attachedToDeck?layout.Freeboard:0);
    }
    public void MoveStructure(ShipGraphicStructure s,double x,double y,double z,bool snapCenter)
    {
        if(!double.IsFinite(x)||!double.IsFinite(y)||!double.IsFinite(z))return;
        if(snapCenter&&Math.Abs(x)<.025)x=0;
        SetStructureWorld(s,x,y,z);StructureChanged(s);
    }
    public void SetStructureSymmetry(ShipGraphicStructure s,bool enabled)
    {
        var mate=StructurePartner(s);
        if(!enabled){if(mate!=null)mate.mirrorId="";s.mirrorId="";Changed();return;}
        var part=StructurePart(s.objectId);
        if(Math.Abs(part.X)<.0001)return;
        if(mate==null){mate=Copy(s);mate.objectId=Id();mate.mirrorId=s.objectId;s.mirrorId=mate.objectId;Ship.graphicParameters.structures.Add(mate);}
        StructureChanged(s);
    }
    public void StructureChanged(ShipGraphicStructure s)
    {
        var pending=new Queue<ShipGraphicStructure>();var visited=new HashSet<string>();pending.Enqueue(s);
        while(pending.Count>0)
        {
            var current=pending.Dequeue();if(!visited.Add(current.objectId))continue;
            SyncStructurePair(current);
            var mate=StructurePartner(current);if(mate!=null)visited.Add(mate.objectId);
            foreach(var child in Ship.graphicParameters.structures.Where(v=>v.parentId==current.objectId||mate!=null&&v.parentId==mate.objectId))pending.Enqueue(child);
        }
        Changed();
    }
    void SyncStructurePair(ShipGraphicStructure s)
    {
        var mate=StructurePartner(s);
        if(mate!=null)
        {
            var world=StructurePart(s.objectId);
            mate.kind=s.kind;mate.name=Copy(s.name);mate.width=s.width;mate.length=s.length;mate.height=s.height;
            mate.fittings=s.fittings?.Select(f=>f with {x=-f.x,heading=-f.heading}).ToArray();
            mate.mastSections=s.mastSections?.Select(v=>v with {}).ToArray();
            mate.yards=s.yards?.Select(v=>v with {angle=-v.angle}).ToArray();
            mate.rigging=s.rigging?.Select(v=>v with {x1=-v.x1,x2=-v.x2}).ToArray();
            mate.halfOutline=s.halfOutline?.ToArray();mate.windowBand=s.windowBand;mate.roofRail=s.roofRail;
            mate.screenedRail=s.screenedRail;mate.forwardWindscreen=s.forwardWindscreen;mate.topMaterial=s.topMaterial;
            mate.style=s.style;mate.wingWidth=s.wingWidth;mate.crossbarWidth=s.crossbarWidth;mate.rakeDegrees=s.rakeDegrees;
            var parent=Structure(s.parentId);var mirrorParent=parent==null?null:StructurePartner(parent);
            mate.parentId=mirrorParent?.objectId??parent?.objectId??"";
            mate.attachedToDeck=s.attachedToDeck;
            SetStructureWorld(mate,-world.X,world.Y,world.Z);
        }
    }
    public void DeleteStructure(ShipGraphicStructure s)
    {
        var removed=new HashSet<string>{s.objectId};var mate=StructurePartner(s);if(mate!=null)removed.Add(mate.objectId);
        var layout=StructureLayout();
        foreach(var child in Ship.graphicParameters.structures.Where(v=>!removed.Contains(v.objectId)&&removed.Contains(v.parentId)))
        {
            var p=layout.Parts.First(v=>v.StructureId==child.objectId);
            child.parentId="";child.attachedToDeck=true;child.x=p.X;child.y=p.Y;child.z=p.Z-layout.Freeboard;
        }
        Ship.graphicParameters.structures.RemoveAll(v=>removed.Contains(v.objectId));
        foreach(var v in Ship.graphicParameters.structures)if(removed.Contains(v.mirrorId))v.mirrorId="";
        if(removed.Contains(Ship.graphicParameters.mainBridgeId))Ship.graphicParameters.mainBridgeId=Ship.graphicParameters.structures.FirstOrDefault(v=>v.kind==ShipGraphicPartKind.Bridge)?.objectId??"";
        Changed();
    }
    public void SetMainBridge(ShipGraphicStructure s)
    {
        if(!ShipGraphicLayoutBuilder.CanBeBridge(s.kind))throw new ArgumentException(nameof(s));
        Ship.graphicParameters.mainBridgeId=s.objectId;Ship.graphicParameters.customObserver=false;Changed();
    }
}
