using System;
using System.Collections.Generic;
using System.Linq;

public static partial class ShipGraphicLayoutBuilder
{
    // A matched pair of automatic wing turrets needs room for both bases on the
    // tapered end deck. Limit only the inferred envelope, never a supplied dimension.
    static bool PairedWing(PlaceholderBatteryRenderRecord battery,PlaceholderMountRenderRecord gun,
        ShipGraphicParameters parameters)
    {
        var opposite=gun.mountLocation switch
        {
            PlaceholderMountLocation.PortForward=>PlaceholderMountLocation.StarboardForward,
            PlaceholderMountLocation.StarboardForward=>PlaceholderMountLocation.PortForward,
            PlaceholderMountLocation.PortAfter=>PlaceholderMountLocation.StarboardAfter,
            PlaceholderMountLocation.StarboardAfter=>PlaceholderMountLocation.PortAfter,
            _=>PlaceholderMountLocation.NotSpecified
        };
        if(opposite==PlaceholderMountLocation.NotSpecified || gun.mountArcs.Any(a=>a.isCrossDeckFire))return false;
        return battery.mountLocationRecords.Any(m=>m.mountLocation==opposite && m.barrels==gun.barrels &&
            m.gunMounting==gun.gunMounting && !m.mountArcs.Any(a=>a.isCrossDeckFire) &&
            parameters?.mounts.Any(o=>o.batteryId==battery.objectId && o.mountRecordId==m.objectId)!=true);
    }

    // Work in metres for clearances. Part coordinates remain fractions of beam and length.
    // Only the generated pose is changed, never firing arcs, saved settings or a live target.
    sealed class MountClearance
    {
        readonly ShipClassPlaceholderRenderInput input;
        readonly ShipClassGraphicLayout layout;
        readonly double length,beam;
        readonly int first;
        readonly List<(ShipGraphicPart Part,Footprint Bounds)> reserved = new();
        const double Gap=.05;

        public MountClearance(ShipClassPlaceholderRenderInput input,ShipClassGraphicLayout layout,
            double length,double beam,int first)
        {
            this.input=input;
            this.layout=layout;
            this.length=length;
            this.beam=beam;
            this.first=first;
        }

        static string Name(ShipGraphicPart p) => p.Kind switch
        {
            ShipGraphicPartKind.Gun => $"gun {p.BatteryIndex+1}.{p.RecordIndex+1}",
            ShipGraphicPartKind.DeckTorpedo => $"launcher {p.RecordIndex+1}",
            _ => string.IsNullOrEmpty(p.SourceStructure?.name?.english) ? p.Kind.ToString() : p.SourceStructure.name.english
        };

        static bool SidePort(ShipGraphicPart p) => p.Kind==ShipGraphicPartKind.Gun &&
            p.Appearance==ShipGunAppearance.Casemate && p.X!=0;

        double Radius(ShipGraphicPart p) =>
            Math.Max(p.BarbetteDiameter,Math.Max(p.Width*beam,p.Length*length))*.5;

        public void Arrange(List<int> automatic,List<(ShipGraphicPart Part,bool ManualHeight)> guns,
            List<(int Upper,int Lower)> elevated,TemplatePlan plan)
        {
            var parts=layout.Parts;
            for(int j=first;j<parts.Count;j++)
                if(parts[j].Kind is ShipGraphicPartKind.Gun or ShipGraphicPartKind.DeckTorpedo
                    && !automatic.Contains(j-first))
                    reserved.Add((parts[j],Bounds(parts[j])));

            // Reserve heavy guns and centreline mounts first. Work up each superfiring stack.
            // A later authored mount already occupies its berth, including a custom launcher.
            int Tier(int i)
            {
                int tier=0;
                for(int j=elevated.Count-1;j>=0;j--)
                    if(elevated[j].Upper==i){tier++;i=elevated[j].Lower;}
                return tier;
            }
            foreach(int i in automatic.OrderBy(i=>parts[first+i].Kind==ShipGraphicPartKind.DeckTorpedo)
                .ThenByDescending(i=>parts[first+i].Caliber).ThenBy(i=>parts[first+i].X!=0).ThenBy(Tier))
            {
                var p=parts[first+i];
                bool gun=p.Kind==ShipGraphicPartKind.Gun;
                var record=gun ? input.batteryRecords[p.BatteryIndex].mountLocationRecords[p.RecordIndex]
                               : input.torpedoMountRecords[p.RecordIndex];
                bool upper=gun && !guns[i].ManualHeight && SidePort(p) &&
                    plan.Berths.TryGetValue((p.BatteryIndex,p.RecordIndex),out var berth) && berth.UpperPort;
                var fit=Place(p,record,i,gun && guns[i].ManualHeight,elevated,upper);
                reserved.Add((fit,Bounds(fit)));
                parts[first+i]=fit;
            }
            // Check barrels only after every obstruction has reached its final position.
            foreach(var i in automatic)
            {
                var gun=parts[first+i];
                if(gun.Kind!=ShipGraphicPartKind.Gun)continue;
                var record=input.batteryRecords[gun.BatteryIndex].mountLocationRecords[gun.RecordIndex];
                var aimed=TryAim(gun,record,out var hit);
                if(aimed==null)
                    layout.Warnings.Add($"No clear rest angle for {Name(gun)}: blocked by {Name(hit)}.");
                else parts[first+i]=aimed;
            }
        }

        // Include the deck edge at both ends and at every intervening hull station.
        // An inset or a sharp shoulder can be narrower than either end of the footprint.
        double DeckRoom(double y,double half)
        {
            double lo=y-half/length,hi=y+half/length;
            if(lo<-.5 || hi>.5)return 0;
            double room=Math.Min(layout.HullPortPosition(true,1,lo,layout.Freeboard).X,
                                 layout.HullPortPosition(true,1,hi,layout.Freeboard).X);
            foreach(var v in layout.Hull)
                if(v.X<0 && v.Y>lo && v.Y<hi)
                    room=Math.Min(room,Math.Abs(layout.HullXAtDepth(v.X,v.Y,0)));
            return room*beam;
        }

        // The stowed bank need not be centred on its pivot. Include the outermost tube,
        // its splay and both ends in the deck footprint, in the same axes as the mesh.
        readonly record struct Footprint(double X,double Y,double W,double L);
        Footprint Bounds(ShipGraphicPart p)
        {
            if(p.Kind==ShipGraphicPartKind.Gun)
            {
                var r=Radius(p);
                return new(0,0,r,r);
            }
            double a=p.RestAngle*Math.PI/180, dx=Math.Sin(a),dy=Math.Cos(a);
            double baseRadius=p.Trainable?Math.Max(.35,p.Width*beam*.6):Math.Max(.2,p.Width*beam*.5);
            double left=-baseRadius,right=baseRadius,aft=-baseRadius,fore=baseRadius;
            for(int i=0;i<p.Barrels;i++)
            {
                double n=i-(p.Barrels-1)*.5, off=n*p.TubeSpacing, angle=a+n*p.TubeSplay*Math.PI/180;
                for(int end=0;end<2;end++)
                {
                    double d=p.BarrelStart+end*p.BarrelLength;
                    double x=dy*off+Math.Sin(angle)*d,y=-dx*off+Math.Cos(angle)*d,r=p.Caliber*.54;
                    double rx=r*Math.Abs(Math.Cos(angle)),ry=r*Math.Abs(Math.Sin(angle));
                    left=Math.Min(left,x-rx);right=Math.Max(right,x+rx);
                    aft=Math.Min(aft,y-ry);fore=Math.Max(fore,y+ry);
                }
            }
            return new((left+right)/2,(fore+aft)/2,(right-left)/2,(fore-aft)/2);
        }

        bool Intersects(ShipGraphicPart s,double x,double y,double w,double l,double bottom,double top)
        {
            if(s.Z>=top || s.Z+s.Height<=bottom+.00001)return false;
            if(s.Kind is ShipGraphicPartKind.Funnel or ShipGraphicPartKind.Mast)
            {
                var z0=Math.Max(0,bottom-s.Z);
                var z1=Math.Min(s.Height,top-s.Z);
                var slope=s.LongitudinalSlope;
                double rx=s.Width*beam/2,ry=s.Length*length/2;
                if(s.Kind==ShipGraphicPartKind.Mast)rx=ry=Math.Max(.12,rx);
                var dx=Math.Max(0,Math.Abs(x-s.X*beam)-w);
                var dy=Math.Max(0,Math.Abs(y-s.Y*length-(z0+z1)*slope/2)-l-(z1-z0)*Math.Abs(slope)/2);
                return dx*dx/(rx*rx)+dy*dy/(ry*ry)<1;
            }
            return s.Overlaps(x/beam,y/length,w/beam,l/length);
        }

        double Bottom(ShipGraphicPart p) => p.Appearance==ShipGunAppearance.Turret && p.Z>layout.Freeboard
            ? layout.Freeboard : p.Z;

        static double Top(ShipGraphicPart p) => p.Z+p.Height+
            (p.Kind==ShipGraphicPartKind.DeckTorpedo?p.Caliber*.54:0);

        ShipGraphicPart Obstacle(ShipGraphicPart p,Footprint f,ShipGraphicPart wall)
        {
            double x=p.X*beam+f.X,y=p.Y*length+f.Y;
            double bottom=Bottom(p);
            double foot=p.Appearance==ShipGunAppearance.Turret?Math.Max(p.Z-.65,bottom):bottom;
            for(int j=0;j<first;j++)
                if(layout.Parts[j]!=wall && Intersects(layout.Parts[j],x,y,f.W+Gap,f.L+Gap,foot,Top(p)))return layout.Parts[j];
            foreach(var (other,b) in reserved)
            {
                if(Top(other)<=bottom || Top(p)<=Bottom(other))continue;
                var dx=Math.Abs(x-other.X*beam-b.X);
                var dy=Math.Abs(y-other.Y*length-b.Y);
                if(dx>=f.W+b.W+Gap || dy>=f.L+b.L+Gap)continue;
                if(p.Kind==ShipGraphicPartKind.Gun && other.Kind==ShipGraphicPartKind.Gun &&
                    dx*dx+dy*dy>=(f.W+b.W+Gap)*(f.W+b.W+Gap))continue;
                return other;
            }
            return null;
        }

        // Only a flush, continuous battery wall can take the upper pair of ports.
        // A short, inset or edited house leaves the battery below the weather deck.
        ShipGraphicPart BatteryWall(ShipGraphicPart p)
        {
            for(int j=0;j<first;j++)
            {
                var s=layout.Parts[j];
                if(s.Kind!=ShipGraphicPartKind.Deckhouse || Math.Abs(s.Z-layout.Freeboard)>.001 ||
                    s.Height<p.Height+.2 || s.Width<.95)continue;
                double x=Math.Sign(p.X)*.49, y=Math.Abs(p.Y)+p.Length/2;
                if(s.Overlaps(x,y) && s.Overlaps(x,-y))return s;
            }
            return null;
        }

        // Launchers can stand on a raised end deck, but not a curved turtleback,
        // a narrow bridge wing or the roof of a deckhouse.
        double LauncherDeck(ShipGraphicPart p,Footprint f)
        {
            double z=layout.Freeboard;
            for(int j=0;j<first;j++)
            {
                var s=layout.Parts[j];
                if(s.Kind!=ShipGraphicPartKind.Deck || s.Width<.8 || s.Z!=layout.Freeboard ||
                    s.StructureStyle==ShipStructureStyle.Turtleback)continue;
                if(s.Overlaps(p.X,p.Y) && s.Overlaps(p.X,p.Y+(f.Y-f.L)/length)
                    && s.Overlaps(p.X,p.Y+(f.Y+f.L)/length))z=Math.Max(z,s.Z+s.Height);
            }
            return z;
        }

        ShipGraphicPart Place(ShipGraphicPart p,PlaceholderMountRenderRecord record,int index,
            bool manualHeight,List<(int Upper,int Lower)> elevated,bool upper)
        {
            bool tube=p.Kind==ShipGraphicPartKind.DeckTorpedo;
            var f=Bounds(p);
            var location=record.mountLocation;
            var (side,station)=Position(location,0,1);
            var sign=Math.Sign(side);
            bool port=SidePort(p);
            var wall=upper?BatteryWall(p):null;
            if(wall!=null)p=p with { Z=wall.Z+(wall.Height-p.Height)/2 };
            bool paired=!tube && !p.AuthoredRestAngle && p.Appearance==ShipGunAppearance.Turret &&
                PairedWing(input.batteryRecords[p.BatteryIndex],record,input.graphicParameters);
            var fallback=p;
            ShipGraphicPart blockedAngle=null;
            ShipGraphicPart staggered=null;
            ShipGraphicPart conflict=null;
            double best=double.PositiveInfinity;
            // On small destroyers all trainable centreline tubes may share the open
            // after deck. "Forward" then denotes the first of the row, not the bow.
            bool sharedDeck=tube && record.Trainable && sign==0 &&
                input.type is PlaceholderShipType.Destroyer or PlaceholderShipType.TorpedoBoat;
            double step=Math.Clamp((tube?.20:.50)/length,.0025,.01);
            double limit=tube?.90:.22;
            for(int k=0;k<=2*(int)Math.Ceiling(limit/step);k++)
            {
                double y=p.Y+(k%2==0?-1:1)*((k+1)/2)*step;
                if(Math.Abs(y)>.49 || !sharedDeck && station!=0 && y*Math.Sign(station)<.05)continue;
                if(!tube && !Ordered(index,y,elevated))continue;
                double x=0;
                if(port)
                {
                    // A casemate penetrates the shell by design. Seat the face on the
                    // local section at gun height instead of pulling it onto the deck.
                    var edge=layout.HullPortPosition(true,sign,y,p.Z+p.Height*.5);
                    if(Math.Abs(edge.X)<p.Width*.5 || Math.Abs(y)+p.Length/2>.5)continue;
                    x=edge.X-sign*p.Width*.25;
                    if(wall!=null && (!wall.Overlaps(x,y-p.Length/2) || !wall.Overlaps(x,y+p.Length/2)))continue;
                }
                else
                {
                    var room=DeckRoom(y+f.Y/length,f.L)-f.W;
                    if(room<0 || sign==0 && Math.Abs(f.X)>room)continue;
                    if(sign!=0)
                    {
                        x=sign*Math.Min(Math.Abs(side),(room-sign*f.X)/beam);
                        if(x*sign<.08 || Math.Abs(x*beam+f.X)>room+.00001)continue;
                    }
                }
                var trial=x==p.X && y==p.Y?p:p with {X=x,Y=y};
                if(tube)
                {
                    var z=LauncherDeck(trial,f);
                    if(trial.Z!=z)trial=trial with {Z=z};
                }
                else if(!manualHeight && !port)
                {
                    var z=SupportedHeight(layout,first,trial);
                    foreach(var link in elevated)
                        if(link.Upper==index)z=Math.Max(z,Top(layout.Parts[first+link.Lower]));
                    if(trial.Z!=z)trial=trial with { Z=z };
                }
                var obstruction=Obstacle(trial,f,wall);
                if(obstruction==null)
                {
                    // A deck position may fit the housing but leave all legal directions
                    // inside a tower or barbette. Try a different berth before giving up.
                    // Preserve a symmetric berth where possible, with a staggered
                    // fallback when a different obstruction makes it necessary.
                    if(paired && Math.Abs(x)*beam<f.W+Gap/2)
                    {
                        staggered??=trial;
                        continue;
                    }
                    if(tube || TryAim(trial,record,out _)!=null)return trial;
                    blockedAngle??=trial;
                    continue;
                }
                // Never fall back to a floating weapon when no unobstructed berth exists.
                var distance=Math.Abs(y-p.Y);
                if(distance<best){best=distance;fallback=trial;conflict=obstruction;}
            }
            if(staggered!=null)return staggered;
            if(blockedAngle!=null)return blockedAngle;
            var reason=conflict!=null ? "blocked by "+Name(conflict) : "insufficient deck area";
            layout.Warnings.Add($"No clear position for {Name(p)} ({location}): {reason}.");
            return fallback;
        }

        bool Ordered(int index,double y,List<(int Upper,int Lower)> links)
        {
            foreach(var link in links)
            {
                if(link.Upper==index && Math.Abs(y)>=Math.Abs(layout.Parts[first+link.Lower].Y))return false;
                if(link.Lower==index && Math.Abs(y)<=Math.Abs(layout.Parts[first+link.Upper].Y))return false;
            }
            return true;
        }

        ShipGraphicPart TryAim(ShipGraphicPart gun,PlaceholderMountRenderRecord record,out ShipGraphicPart hit)
        {
            hit=BarrelObstacle(gun,gun.RestAngle);
            if(hit==null)return gun;
            if(!record.fixedMount && !gun.AuthoredRestAngle)
            {
                for(int i=1;i<=72;i++)
                {
                    var angle=Constrain(record,gun.RestAngle+(i%2==0?-1:1)*((i+1)/2)*5);
                    if(angle==gun.RestAngle || BarrelObstacle(gun,angle)!=null)continue;
                    var a=angle*Math.PI/180;
                    return gun with {RestAngle=angle,DirectionX=Math.Sin(a),DirectionY=Math.Cos(a)};
                }
            }
            return null;
        }

        ShipGraphicPart BarrelObstacle(ShipGraphicPart gun,double angle)
        {
            double a=angle*Math.PI/180,dx=Math.Sin(a),dy=Math.Cos(a);
            double axis=gun.Z+gun.Height*(gun.Appearance==ShipGunAppearance.Turret?.5:.7);
            double radius=gun.Caliber*.5;
            double spacing=gun.Width*beam/Math.Max(2,gun.Barrels+1);
            int steps=Math.Clamp((int)Math.Ceiling(gun.ExposedBarrelLength/.25),1,128);
            for(int barrel=0;barrel<gun.Barrels;barrel++)
            {
                var off=(barrel-(gun.Barrels-1)*.5)*spacing;
                double px=gun.X*beam+gun.GunPivotOffset.X+dy*off,py=gun.Y*length+gun.GunPivotOffset.Y-dx*off;
                double half=gun.ExposedBarrelLength/steps*.5;
                for(int j=0;j<steps;j++)
                {
                    var d=gun.BarrelFace+(2*j+1)*half;
                    double x=px+dx*d,y=py+dy*d,w=radius+Math.Abs(dx)*half,l=radius+Math.Abs(dy)*half;
                    for(int s=0;s<first;s++)
                        if(Intersects(layout.Parts[s],x,y,w,l,axis-radius,axis+radius))return layout.Parts[s];
                    foreach(var (other,b) in reserved)
                    {
                        if(ReferenceEquals(other,gun) || axis-radius>=Top(other) || axis+radius<=Bottom(other))continue;
                        if(Math.Abs(x-other.X*beam-b.X)<w+b.W && Math.Abs(y-other.Y*length-b.Y)<l+b.L)return other;
                    }
                }
            }
            return null;
        }
    }
}
