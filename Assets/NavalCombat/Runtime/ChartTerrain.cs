using System.IO.Compression;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
    // Files are indexed by latitude band. Each entry is an independent raw DEFLATE
    // stream, so a pan never requires reading the surrounding tiles or a whole pack.
    internal sealed class ChartTerrain
    {
        public const int Columns = 72, Rows = 36;
        const int RowsPerPack = 3, Levels = 3, TileCount = Columns * Rows;
        const int Budget = 64 * 1024 * 1024, Workers = 3;
        static readonly int[] Sizes = { 240, 600, 1200 };
        static readonly Color32[] Palette = CreatePalette();

        sealed class Pixels
        {
            public int Width, Height;
            public Color32[] Colors;
            public string Error;
        }

        sealed class Entry
        {
            public Texture2D Texture;
            public int LastUse;
        }

        readonly ContentFiles files;
        readonly VisualElement owner;
        readonly IVisualElementScheduledItem pump;
        readonly Dictionary<int, Entry> resident = new();
        readonly Dictionary<int, Task<Pixels>> loading = new();
        readonly HashSet<int> failed = new();
        readonly List<int> wanted = new();
        readonly List<int> finished = new();
        int used, version, level;

        public ChartTerrain(VisualElement owner, ContentFiles files)
        {
            this.owner = owner;
            this.files = files;
            pump = owner.schedule.Execute(Update).Every(16);
            pump.Pause();
        }

        public static int Level(float tilePixels) => tilePixels < 360 ? 0 : tilePixels < 865 ? 1 : 2;

        // In-flight requests are bounded. Only the current viewport can queue more work.
        public void Request(int lod, IReadOnlyList<int> visible)
        {
            version++;
            level = lod;
            wanted.Clear();
            foreach (int id in visible)
            {
                int key = level * TileCount + id;
                if (resident.TryGetValue(key, out var hit)) hit.LastUse = version;
                else if (!failed.Contains(key)) wanted.Add(key);
            }
            Trim();
            if (wanted.Count > 0 || loading.Count > 0) pump.Resume();
        }

        public Texture2D Get(int id)
        {
            if (resident.TryGetValue(level * TileCount + id, out var exact)) return exact.Texture;
            // Retain a previous scale until its replacement has arrived.
            for (int l = Levels - 1; l >= 0; --l)
                if (resident.TryGetValue(l * TileCount + id, out var old)) return old.Texture;
            return null;
        }

        void Update()
        {
            finished.Clear();
            int upload = 0;
            foreach (var pair in loading)
            {
                if (!pair.Value.IsCompleted) continue;
                int key = pair.Key;
                finished.Add(key);
                if (!wanted.Remove(key)) continue;
                var pixels = pair.Value.Result;
                if (pixels.Error != null)
                {
                    if (failed.Count == 0) Debug.LogWarning("Using the overview chart. " + pixels.Error);
                    failed.Add(key);
                    continue;
                }
                var texture = new Texture2D(pixels.Width, pixels.Height, TextureFormat.RGBA32, false)
                {
                    name = "Chart terrain " + key, wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave
                };
                texture.SetPixels32(pixels.Colors);
                texture.Apply(false, true);
                resident.Add(key, new Entry { Texture = texture, LastUse = version });
                used += pixels.Colors.Length * 4;
                upload += pixels.Colors.Length;
                if (upload >= 700000) break;
            }
            foreach (int key in finished) loading.Remove(key);
            if (upload > 0)
            {
                Trim();
                owner.MarkDirtyRepaint();
            }
            foreach (int key in wanted)
            {
                if (loading.Count == Workers) break;
                if (!loading.ContainsKey(key)) loading.Add(key, Task.Run(() => Decode(files, key)));
            }
            if (loading.Count == 0) pump.Pause();
        }

        void Trim()
        {
            while (used > Budget)
            {
                int oldest = version, victim = -1;
                foreach (var pair in resident)
                    if (pair.Value.LastUse < oldest) { oldest = pair.Value.LastUse; victim = pair.Key; }
                if (victim < 0) break; // Visible tiles take priority over the soft budget.
                var texture = resident[victim].Texture;
                used -= texture.width * texture.height * 4;
                resident.Remove(victim);
                UnityEngine.Object.Destroy(texture);
            }
        }

        public void Clear()
        {
            pump.Pause();
            wanted.Clear();
            loading.Clear(); // Detached reads finish on workers without creating Unity objects.
            foreach (var entry in resident.Values) UnityEngine.Object.Destroy(entry.Texture);
            resident.Clear();
            failed.Clear();
            used = 0;
        }

        static Pixels Decode(ContentFiles files, int key)
        {
            int id = key % TileCount, lod = key / TileCount, pack = id / (Columns * RowsPerPack);
            string name = $"Geography/Terrain/Terrain{pack:00}.bytes";
            try
            {
                return files.Read(name, path =>
                {
                    using var stream = File.OpenRead(path);
                    using var reader = new BinaryReader(stream);
                    if (reader.ReadUInt32() != 0x31544347 || reader.ReadInt32() != pack ||
                        reader.ReadInt32() != RowsPerPack || reader.ReadInt32() != Levels)
                        throw new InvalidDataException("Invalid chart terrain header.");
                    foreach (int size in Sizes)
                        if (reader.ReadInt32() != size) throw new InvalidDataException("Wrong terrain resolution.");
                    stream.Seek(((id % (Columns * RowsPerPack)) * Levels + lod) * 12L, SeekOrigin.Current);
                    int offset = reader.ReadInt32(), length = reader.ReadInt32(), planes = reader.ReadInt32();
                    if (offset < 0 || length <= 0 || length > 4000000 || (long)offset + length > stream.Length ||
                        planes < 1 || planes > 3) throw new InvalidDataException("Invalid chart terrain entry.");
                    int width = Sizes[lod] + 2, height = planes == 3 ? 2 * width : width;
                    stream.Position = offset;
                    using var compressed = new MemoryStream(reader.ReadBytes(length));
                    using var data = new DeflateStream(compressed, CompressionMode.Decompress);
                    var indices = new byte[width * height];
                    int total = 0;
                    while (total < indices.Length)
                    {
                        int count = data.Read(indices, total, indices.Length - total);
                        if (count == 0) throw new EndOfStreamException();
                        total += count;
                    }
                    var colors = new Color32[total];
                    for (int i = 0; i < total; i++) colors[i] = Palette[indices[i]];
                    return new Pixels { Width = width, Height = height, Colors = colors };
                });
            }
            catch (Exception e) { return new Pixels { Error = name + " " + e.Message }; }
        }

        static Color32[] CreatePalette()
        {
            var colors = new Color32[73];
            for (int i = 0; i < 15; i++)
            {
                float d = (i - 7) * 3.5f;
                colors[i] = new Color32((byte)(73 + d), (byte)(87 + .91f*d), (byte)(81 + .72f*d), 255);
            }
            for (int i = 0; i < 8; i++)
            {
                colors[16+i] = Color32.Lerp(new Color32(73,87,81,255), new Color32(126,153,148,255), i / 7f);
                colors[24+i] = Color32.Lerp(new Color32(119,144,137,255), new Color32(42,70,78,255), i / 7f);
            }
            Color32[] depths = { new(55,85,87,255), new(49,78,82,255), new(44,72,78,255),
                new(32,56,64,255), new(25,46,55,255), new(20,39,47,255) };
            for (int i = 0; i < depths.Length - 1; i++)
                for (int t = 0; t <= 8; t++)
                {
                    var water = Color32.Lerp(depths[i], depths[i+1], t / 8f);
                    colors[32 + i*8 + t] = Color32.Lerp(water, new Color32(102,147,150,255),
                        (i < 2 ? .16f : .28f) * Mathf.Max(0, 1 - Mathf.Abs(t - 4) / 4f));
                }
            return colors;
        }
    }
}
