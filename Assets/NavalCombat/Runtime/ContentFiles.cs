using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace NavalCombat.Unity
{
    /// <summary>Desktop data packs. Resolve game-relative names only, never Unity object references.</summary>
    public sealed class ContentFiles
    {
        [Serializable]
        sealed class Manifest
        {
            public string id = "";
            public bool enabled = true;
            public int priority = 0;
        }

        static ContentFiles current;
        public static string ModsFolder => Path.Combine(UnityEngine.Application.persistentDataPath, "Mods");
        public static ContentFiles Current => current ??= new ContentFiles(UnityEngine.Application.streamingAssetsPath,
            UnityEngine.Application.isPlaying ? ModsFolder : null);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            // Start each play session with a fresh directory list, including with domain reload disabled.
            current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Initialize() => _ = Current;

        readonly List<string> roots = new();
        readonly Dictionary<string, Texture2D> textures = new();
        public string BuiltIn => roots[0];

        public ContentFiles(string builtIn, string modsFolder)
        {
            roots.Add(builtIn);
            if (string.IsNullOrEmpty(modsFolder) || !Directory.Exists(modsFolder)) return;
            var packs = new List<(string path, int priority)>();
            foreach (var path in Directory.EnumerateDirectories(modsFolder))
            {
                var file = Path.Combine(path, "mod.json");
                if (!File.Exists(file)) continue; // Wardrobe-only packs have their own loader.
                try
                {
                    var manifest = new Manifest();
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(file), manifest);
                    if (manifest.id != Path.GetFileName(path)) throw new InvalidDataException("Pack id must match its folder.");
                    if (manifest.enabled) packs.Add((path, manifest.priority));
                }
                catch (Exception e) { Debug.LogWarning($"Ignoring {file}: {e.Message}"); }
            }
            roots.AddRange(packs.OrderBy(p => p.priority).ThenBy(p => p.path, StringComparer.Ordinal).Select(p => p.path));
        }

        public bool PackEnabled(string directory) => !File.Exists(Path.Combine(directory, "mod.json")) ||
            roots.Contains(directory, StringComparer.Ordinal);

        public static string Relative(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("Empty content path.");
            path = path.Replace('\\', '/');
            foreach (string part in path.Split('/'))
                if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') || part.Contains(':') ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidDataException($"Invalid content path: {path}");
            return path;
        }

        // Enumerate low priority first for key-based merging.
        public IEnumerable<string> Layers(string name)
        {
            var relative = Relative(name);
            foreach (var root in roots)
            {
                var file = Path.Combine(root, relative);
                if (File.Exists(file)) yield return file;
            }
        }

        public string Resolve(string name) => Layers(name).LastOrDefault() ?? Path.Combine(BuiltIn, Relative(name));
        public IEnumerable<string> PackFiles(string directory)
        {
            var relative = Relative(directory);
            return roots.Select(r => Path.Combine(r, relative)).Where(Directory.Exists)
                .SelectMany(dir => Directory.EnumerateFiles(dir).OrderBy(file => file, StringComparer.Ordinal));
        }

        public IEnumerable<string> List(string directory, string suffix)
        {
            return PackFiles(directory).Select(Path.GetFileName)
                .Where(f => f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal).OrderBy(f => f, StringComparer.Ordinal);
        }

        public T Read<T>(string name, Func<string, T> parse)
        {
            var relative = Relative(name);
            for (int i = roots.Count - 1; i > 0; i--)
            {
                var file = Path.Combine(roots[i], relative);
                if (!File.Exists(file)) continue;
                try { return parse(file); }
                catch (Exception e) { Debug.LogWarning($"Ignoring {file}: {e.Message}"); }
            }
            return parse(Path.Combine(BuiltIn, relative));
        }
        public string Text(string name) => Read(name, File.ReadAllText);
        public byte[] Bytes(string name) => Read(name, File.ReadAllBytes);

        // Wait for decoding and instantiation before accepting a pack's candidate.
        // Cancellation belongs to the caller, not to a broken override.
        public async Task<T> ReadAsync<T>(string name, Func<string, Task<T>> parse)
        {
            var relative = Relative(name);
            for (int i = roots.Count - 1; i > 0; i--)
            {
                var file = Path.Combine(roots[i], relative);
                if (!File.Exists(file)) continue;
                try { return await parse(file); }
                catch (Exception e) when (e is not OperationCanceledException)
                { Debug.LogWarning($"Ignoring {file}: {e.Message}"); }
            }
            return await parse(Path.Combine(BuiltIn, relative));
        }

        public void Merge(string name, Action<string> apply)
        {
            foreach (var path in Layers(name))
            {
                try { apply(File.ReadAllText(path)); }
                catch (Exception e) when (path != Path.Combine(BuiltIn, name))
                { Debug.LogWarning($"Ignoring {path}: {e.Message}"); }
            }
        }

        // Shared across the two campaign scenes. Unity releases the
        // runtime textures on exiting play mode. Keep a single non-readable copy in play.
        public Texture2D Chart => Texture("Geography/AdmiraltyChart.png", true);
        public Texture2D Texture(string name, bool mipmaps = false)
        {
            if (textures.TryGetValue(name, out var existing) && existing) return existing;
            return textures[name] = Read(name, path =>
            {
                byte[] data = File.ReadAllBytes(path);
                // Request block compression for the 4K campaign chart on desktop.
                var format = mipmaps && SystemInfo.SupportsTextureFormat(TextureFormat.DXT5)
                    ? TextureFormat.DXT5 : TextureFormat.RGBA32;
                var image = new Texture2D(4, 4, format, mipmaps)
                    { name = Path.GetFileNameWithoutExtension(path), wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                try
                {
                    if (!image.LoadImage(data, true)) throw new InvalidDataException("Invalid image: " + path);
                    return image;
                }
                catch
                {
                    if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(image);
                    else UnityEngine.Object.DestroyImmediate(image);
                    throw;
                }
            });
        }
    }
}
