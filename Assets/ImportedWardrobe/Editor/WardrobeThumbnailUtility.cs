using System.IO;
using UnityEditor;
using UnityEngine;

public static class WardrobeThumbnailUtility
{
    // Resize the source file as well as its import limit; keep the existing GUID.
    public static void Configure(string path)
    {
        var source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(source, File.ReadAllBytes(path)))
            throw new IOException("Cannot decode wardrobe thumbnail: " + path);
        if (source.width != 128 || source.height != 128)
        {
            var result = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            var pixels = new Color[128 * 128];
            float scale = 128f / Mathf.Max(source.width, source.height);
            float width = source.width * scale, height = source.height * scale;
            float left = (128 - width) / 2, bottom = (128 - height) / 2;
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    Color color = Color.clear;
                    // Supersample the reduction while preserving aspect ratio.
                    for (int sy = 0; sy < 4; sy++)
                        for (int sx = 0; sx < 4; sx++)
                        {
                            float u = (x + (sx + .5f) / 4 - left) / width;
                            float v = (y + (sy + .5f) / 4 - bottom) / height;
                            if (u >= 0 && u <= 1 && v >= 0 && v <= 1)
                                color += source.GetPixelBilinear(u, v) / 16;
                        }
                    pixels[y * 128 + x] = color;
                }
            result.SetPixels(pixels);
            result.Apply();
            File.WriteAllBytes(path, result.EncodeToPNG());
            Object.DestroyImmediate(result);
        }
        Object.DestroyImmediate(source);
        AssetDatabase.ImportAsset(path);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.maxTextureSize = 128;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
    }

    public static int NormalizeAll()
    {
        int count = 0;
        foreach (string path in Directory.GetFiles("Assets/ImportedWardrobe", "*Preview.png", SearchOption.AllDirectories))
        {
            Configure(path.Replace('\\', '/'));
            count++;
        }
        return count;
    }
}
