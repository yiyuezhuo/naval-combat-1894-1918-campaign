using System;
using System.Xml.Serialization;

// Mast-local dimensions in metres. Sections stack upwards from the foot.
public sealed record ShipMastSection
{
    [XmlAttribute] public double height, bottomDiameter, topDiameter;
    public bool IsValid => height > 0 && bottomDiameter > 0 && topDiameter > 0
        && double.IsFinite(height + bottomDiameter + topDiameter);
}

public sealed record ShipMastYard
{
    // Measured from the foot. At zero degrees the yard is athwartships.
    // Positive angles swing the starboard end aft.
    [XmlAttribute] public double height, span, diameter, tipDiameter, angle;
    public bool IsValid => height >= 0 && span > 0 && diameter > 0
        && tipDiameter >= 0 && double.IsFinite(height + span + diameter + tipDiameter) && double.IsFinite(angle);

    public (double X, double Y, double Z) Tip(int side, double slope)
    {
        double a = angle * (Math.PI / 180);
        double r = side * span / 2;
        return (r * Math.Cos(a), height * slope - r * Math.Sin(a), height);
    }
}

public sealed record ShipRiggingLine
{
    // X starboard, Y forward from the mast axis at Z, Z above the foot.
    // Sag is the vertical drop at midspan, independent of the mast's rake.
    [XmlAttribute] public double x1, y1, z1, x2, y2, z2, diameter, sag;

    public bool IsValid => diameter > 0 && sag >= 0 && double.IsFinite(diameter + sag)
        && double.IsFinite(Math.Abs(x1) + Math.Abs(x2) + Math.Abs(y1) + Math.Abs(y2) + Math.Abs(z1) + Math.Abs(z2))
        && (x1 != x2 || y1 != y2 || z1 != z2);

    public (double X, double Y, double Z) Point(double t, double slope)
    {
        double z = z1 + (z2 - z1) * t;
        return (x1 + (x2 - x1) * t, y1 + (y2 - y1) * t + slope * z, z - 4 * sag * t * (1 - t));
    }
}
