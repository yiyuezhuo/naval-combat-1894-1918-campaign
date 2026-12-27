using System;
using System.Collections.Generic;
using System.Linq;
using Extra = NavalCombatCore.ExtraShipType;
using Loc = PlaceholderMountLocation;
using Type = PlaceholderShipType;
using Template = ShipLayoutTemplate;

public enum ShipLayoutTemplate
{
    Automatic, Conventional, CentralBattery, Echelon, ForwardEchelon, Diamond,
    SingleEnd, ProtectedCruiser, ArmoredCruiser, PreDreadnought,
    MultipleCentreline, Superfiring, Turtleback, LongForecastle
}

public static partial class ShipGraphicLayoutBuilder
{
    sealed record GunEntry(PlaceholderMountRenderRecord Record,int Battery,int RecordIndex,double Caliber,string BatteryId)
    {
        public Loc Location => Record.mountLocation;
        public int Side => Location switch
        {
            Loc.PortForward or Loc.PortMidship or Loc.PortAfter => -1,
            Loc.StarboardForward or Loc.StarboardMidship or Loc.StarboardAfter => 1,
            _ => 0
        };
        public int End => Location switch
        {
            Loc.PortForward or Loc.Forward or Loc.StarboardForward => 1,
            Loc.PortAfter or Loc.After or Loc.StarboardAfter => -1,
            _ => 0
        };
    }

    // The gun groups describe sectors, not exact stations. Use the largest mounted
    // calibre across batteries (including split batteries of the same calibre).
    static Template SelectTemplate(ShipClassPlaceholderRenderInput input,List<GunEntry> guns,GunEntry[] main)
    {
        if(input.type==Type.LandBattery)return Template.Conventional;
        var requested=input.graphicParameters?.layoutTemplate??Template.Automatic;
        if(requested!=Template.Automatic && Enum.IsDefined(typeof(Template),requested))return requested;
        int year=input.referenceYear;
        if(input.type is Type.Destroyer or Type.TorpedoBoat)
            return year is >0 and <1906 || input.type==Type.TorpedoBoat && Dimensions(input).Length<55
                ? Template.Turtleback : Template.LongForecastle;
        if(input.type is not (Type.Battleship or Type.Battlecruiser or Type.ArmoredCruiser or Type.LightCruiser))
            return Template.Conventional;

        var extra=input.extraShipType;
        bool early=extra==Extra.Ironclad || year is >0 and <1906;
        if(main.Length>0 && main[0].Caliber>=7)
        {
            bool forward=main.Any(g=>g.Location==Loc.Forward), aft=main.Any(g=>g.Location==Loc.After);
            int centre=main.Count(g=>g.Location==Loc.Midship);
            bool opposed=main.Any(g=>g.Side<0) && main.Any(g=>g.Side>0);
            if(opposed && main.Length==2 && main.All(g=>g.Record.barrels>=2) &&
                (main.Any(g=>g.Record.mountArcs.Any(a=>a.isCrossDeckFire)) || extra==Extra.Ironclad))
            {
                // Cross-deck fire identifies a stagger but cannot specify its hand.
                bool endGuns=guns.Any(g=>g.Location==Loc.Forward) && guns.Any(g=>g.Location==Loc.After);
                return endGuns || main.Any(g=>g.End>0) ? Template.ForwardEchelon : Template.Echelon;
            }
            if(early && opposed && main.Count(g=>g.Side!=0 && g.End==0 && g.Record.barrels==1)>=4)
                return Template.CentralBattery;
            if(forward && aft && opposed && main.Length==4 && main.All(g=>!g.Record.casemate))
            {
                if(early)return Template.Diamond;
                if(main[0].Caliber>=10)return Template.Echelon;
            }
            if(early && main.Length==1 && (forward || aft))return Template.SingleEnd;
            if(forward && aft && centre>0 && main.All(g=>g.Side==0))return Template.MultipleCentreline;
            if(main.Any(g=>g.End!=0 && g.Side==0 && !string.IsNullOrEmpty(g.Record.superfiresOverMountId)))
                return Template.Superfiring;
        }
        if(input.type==Type.LightCruiser && (extra==Extra.ProtectedCruiser ||
            year is >0 and <1906 && extra==Extra.NotSpecified && input.displacementTons>=2000))
            return Template.ProtectedCruiser;
        if(input.type==Type.ArmoredCruiser && input.displacementTons>=7000 && extra!=Extra.Ironclad)
            return Template.ArmoredCruiser;
        if(input.type==Type.Battleship && (extra==Extra.Predreatought ||
            extra==Extra.NotSpecified && year is >=1890 and <1906))return Template.PreDreadnought;
        return Template.Conventional;
    }

    // Preferred values only. Apply these before ordering linked tiers and fitting
    // the house. The final clearance pass still sees every battery and launcher.
    sealed record Berth(double Y,ShipGunAppearance? Style=null,double? Angle=null,bool UpperPort=false);
    sealed class TemplatePlan
    {
        public readonly Template Kind;
        public readonly bool HeavyAft;
        public readonly bool EndTurrets;
        public readonly int Midships;
        public readonly Dictionary<(int,int),Berth> Berths=new();

        public TemplatePlan(ShipClassPlaceholderRenderInput input,List<GunEntry> guns)
        {
            double largest=guns.Count==0?0:guns.Max(g=>g.Caliber);
            var main=guns.Where(g=>g.Caliber==largest).ToArray();
            Kind=SelectTemplate(input,guns,main);
            HeavyAft=main.Any(g=>g.Location==Loc.After) && !main.Any(g=>g.Location==Loc.Forward);
            EndTurrets=main.Any(g=>g.Location==Loc.Forward) && main.Any(g=>g.Location==Loc.After);
            Midships=main.Count(g=>g.Location==Loc.Midship);
            if(Kind==Template.Conventional)return;
            void Set(GunEntry g,double y,ShipGunAppearance? style=null,double? angle=null)
                => Berths[(g.Battery,g.RecordIndex)]=new(y,g.Record.fixedMount?null:style,angle);
            void Row(IEnumerable<GunEntry> source,double fore,double aft,ShipGunAppearance? style=null,bool twoTiers=false)
            {
                // Sort mirrored groups bow to stern, including mounts with restricted arcs.
                var row=source.OrderByDescending(g=>g.End).ThenBy(g=>Normalize(g.Side*DefaultAngle(g.Record))).ToArray();
                for(int i=0;i<row.Length;i++)
                {
                    var g=row[i];
                    if(twoTiers && row.Length>=6 && (i==1 || i==row.Length-2))
                        Berths[(g.Battery,g.RecordIndex)]=new(i==1?.128:-.128,UpperPort:true);
                    else Set(g,row.Length==1?(fore+aft)/2:fore+(aft-fore)*i/(row.Length-1),style);
                }
            }
            foreach(int sign in new[]{-1,1})
            {
                var end=main.Where(g=>g.Side==0 && g.End==sign).ToArray();
                var wing=main.Where(g=>g.Side==sign).ToArray();
                var side=guns.Where(g=>g.Side==sign && g.Caliber<largest).ToArray();
                var casemates=side.Where(g=>g.Record.casemate).ToArray();
                switch(Kind)
                {
                    case Template.CentralBattery:
                        Row(wing,.14,-.14,ShipGunAppearance.Casemate);
                        foreach(var g in end)Set(g,sign*(g.Record.barrels>1?.27:.39),
                            g.Record.barrels>1?null:ShipGunAppearance.Casemate);
                        Row(side,.26,-.26,ShipGunAppearance.Shield);
                        break;
                    case Template.ForwardEchelon:
                    case Template.Echelon:
                        bool forward=Kind==Template.ForwardEchelon;
                        foreach(var g in wing)
                            Set(g,forward?(sign>0?.22:.125):-.065*sign,null,forward||sign<0?0:180);
                        foreach(var g in guns.Where(g=>g.Side==0 && g.End==sign))
                            Set(g,sign*(EndTurrets?.295:.398),forward && !g.Record.casemate?ShipGunAppearance.Turret:null);
                        Row(casemates,.22,-.22);
                        break;
                    case Template.Diamond:
                        Row(end,sign*.33,sign*.33);
                        Row(wing,-.015,-.015);
                        Row(casemates,.155,-.155);
                        foreach(var g in side.Where(g=>g.End!=0 && !g.Record.casemate))
                            Set(g,g.End>0?.255:-.235,null,g.End>0?sign*40:sign*130);
                        break;
                    case Template.SingleEnd:
                        Row(end,sign*.26,sign*.26,input.type==Type.LightCruiser && largest>=10 &&
                            end.Length==1 && end[0].Record.barrels==1 ? ShipGunAppearance.HoodedShield:null);
                        Row(side.Where(g=>g.Caliber>=7),.16,-.215,ShipGunAppearance.Casemate);
                        Row(casemates.Where(g=>g.Caliber<7),HeavyAft?.26:.12,HeavyAft?-.14:-.17);
                        break;
                    case Template.ProtectedCruiser:
                        Row(end,sign*.34,sign*.34);
                        if(wing.Length==1 && wing[0].End==0 && largest<=6.5 && side.Length>=3 && end.Length>0)
                            Set(wing[0],.28,null,sign*55);
                        else if(wing.Length>=3)Row(wing,.225,-.225);
                        foreach(var g in side.Where(g=>g.End!=0 && !g.Record.casemate))
                            Set(g,g.End*.322,null,g.End>0?sign*55:sign*125);
                        Row(side.Where(g=>g.End==0),.125,-.125);
                        break;
                    case Template.ArmoredCruiser:
                    case Template.PreDreadnought:
                        Row(end,sign*.303,sign*.303);
                        double extent=Kind==Template.PreDreadnought?.156:.195;
                        Row(side.Where(g=>!g.Record.casemate && g.Caliber>=5.9),extent,-extent);
                        Row(casemates,.215,-.215,twoTiers:Kind==Template.PreDreadnought);
                        break;
                    case Template.MultipleCentreline:
                    case Template.Superfiring:
                        double outer=sign>0?.30:.318;
                        if(Kind==Template.MultipleCentreline && end.Length==1 && sign>0)outer=.275;
                        Row(end,sign*outer,sign*(end.Length>1?.21:outer));
                        Row(casemates,.245,-.245);
                        break;
                    case Template.Turtleback:
                    case Template.LongForecastle:
                        if(end.Length==1)Set(end[0],sign>0?.32:-.37);
                        break;
                }
            }
            if(Kind==Template.MultipleCentreline)
            {
                var middle=main.Where(g=>g.Location==Loc.Midship).ToArray();
                if(Midships>1)Row(middle,.05,-.11);
                else Row(middle,0,0);
            }
        }
    }
}
