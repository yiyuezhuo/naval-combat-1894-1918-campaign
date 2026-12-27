using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using GLTFast.Loading;
using GLTFast.Logging;
using NavalCombat.Unity;
using UnityEngine;

namespace Campaign3
{
    // One import per GLB per room. Repeated placements share meshes and textures,
    // while each instance keeps its own hierarchy and renderer material slots.
    internal sealed class CouncilModels : IDisposable, IDownloadProvider
    {
        readonly Dictionary<string, GltfImport> imports = new();

        // A pack supplies a complete GLB. Never follow a mod's external buffer or image URI.
        Task<IDownload> IDownloadProvider.Request(Uri url) => throw External();
        Task<ITextureDownload> IDownloadProvider.RequestTexture(Uri url, bool nonReadable) => throw External();
        static InvalidDataException External() => new("Embed all buffers and textures in the council GLB.");

        public async Task PlaceAsync(ContentFiles files, string file, Transform parent, CancellationToken token)
        {
            if (!file.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Expected a GLB file at " + file);
            if (imports.TryGetValue(file, out var cached))
            {
                await InstantiateAsync(cached, parent, token);
                return;
            }

            imports[file] = await files.ReadAsync(file, async path =>
            {
                var bytes = await File.ReadAllBytesAsync(path, token);
                if (bytes.Length < 20 || BitConverter.ToUInt32(bytes, 0) != 0x46546C67 ||
                    BitConverter.ToUInt32(bytes, 4) != 2 || BitConverter.ToUInt32(bytes, 8) != bytes.Length)
                    throw new InvalidDataException("Invalid GLB 2.0 header in " + path);

                var log = new CollectingLogger();
                var model = new GltfImport(this, new UninterruptedDeferAgent(), logger: log);
                try
                {
                    var settings = new ImportSettings
                    {
                        AnimationMethod = AnimationMethod.None,
                        GenerateMipMaps = true,
                        AnisotropicFilterLevel = 2
                    };
                    bool ok = await model.Load(bytes, importSettings: settings, cancellationToken: token);
                    token.ThrowIfCancellationRequested();
                    var error = log.Items?.FirstOrDefault(i => i.Type == LogType.Error);
                    if (!ok || error != null || model.SceneCount == 0 || model.Meshes == null)
                        throw new InvalidDataException($"Cannot import {path}. {error}");
                    // Static props only. Subsequent placements reuse the GPU buffers.
                    foreach (var mesh in model.Meshes)
                        if (mesh.isReadable) mesh.UploadMeshData(true);
                    await InstantiateAsync(model, parent, token);
                    return model;
                }
                catch
                {
                    model.Dispose();
                    throw;
                }
            });
        }

        static async Task InstantiateAsync(GltfImport model, Transform parent, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var settings = new InstantiationSettings { Layer = CouncilScene.Layer, Mask = ComponentType.Mesh };
            var instance = new GameObject("GLB") { layer = CouncilScene.Layer };
            instance.transform.SetParent(parent, false);
            try
            {
                var builder = new GameObjectInstantiator(model, instance.transform, settings: settings);
                bool ok = await model.InstantiateSceneAsync(builder, model.DefaultSceneIndex ?? 0, token);
                token.ThrowIfCancellationRequested();
                var renderers = instance.GetComponentsInChildren<Renderer>(true);
                if (!ok || renderers.Length == 0 || renderers.Any(r => r.sharedMaterials.Any(m => !m)))
                    throw new InvalidDataException($"Missing geometry or material in {parent.name}.");
            }
            catch
            {
                // A failed candidate must leave no children behind for the lower layer.
                if (instance)
                {
                    instance.SetActive(false);
                    instance.transform.SetParent(null, false);
                    if (Application.isPlaying) UnityEngine.Object.Destroy(instance);
                    else UnityEngine.Object.DestroyImmediate(instance);
                }
                throw;
            }
        }

        public void Dispose()
        {
            foreach (var model in imports.Values) model.Dispose();
        }
    }
}
