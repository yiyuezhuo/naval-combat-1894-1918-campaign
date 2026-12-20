namespace LandCombat.Core;

/// <summary>Seeded gradient noise sampled in world space, independent of dimensions and traversal order.</summary>
internal sealed class TerrainNoise(int seed)
{
    private static double Mix(double a, double b, double t) => a + (b - a) * t;
    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);
    private double Gradient(int x, int y, double dx, double dy)
    {
        uint hash;
        unchecked
        {
            hash = (uint)seed ^ (uint)x * 0x9e3779b9u ^ (uint)y * 0x85ebca6bu;
            hash ^= hash >> 16; hash *= 0x7feb352du; hash ^= hash >> 15; hash *= 0x846ca68bu; hash ^= hash >> 16;
        }
        return (hash & 7) switch { 0 => dx, 1 => -dx, 2 => dy, 3 => -dy,
            4 => (dx + dy) * .7071067811865476, 5 => (dx - dy) * .7071067811865476,
            6 => (-dx + dy) * .7071067811865476, _ => (-dx - dy) * .7071067811865476 };
    }
    private double Sample(double x, double y)
    {
        x += 17.371; y += 43.719;
        var ix = (int)Math.Floor(x); var iy = (int)Math.Floor(y); var dx = x - ix; var dy = y - iy;
        return Math.Clamp(Mix(Mix(Gradient(ix, iy, dx, dy), Gradient(ix + 1, iy, dx - 1, dy), Fade(dx)),
            Mix(Gradient(ix, iy + 1, dx, dy - 1), Gradient(ix + 1, iy + 1, dx - 1, dy - 1), Fade(dx)), Fade(dy)) * 1.4142135623730951, -1, 1);
    }
    public double Fractal(double x, double y, double scale, double gain = .5, bool ridged = false)
    {
        double sum = 0, weight = 0, amplitude = 1;
        for (var octave = 0; octave < 4; octave++)
        {
            var n = Sample(x / scale + octave * 31.17, y / scale - octave * 19.31);
            sum += amplitude * (ridged ? 1 - Math.Abs(n) : (n + 1) / 2); weight += amplitude;
            scale /= 2; amplitude *= gain;
        }
        return sum / weight;
    }
}
