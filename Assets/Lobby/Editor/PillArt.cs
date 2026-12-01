using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace IPZ.Lobby
{
    public static class PillArt
    {
        public const string Folder = "Assets/Lobby/Buttons";
        const float FacePixelsPerUnit = 150f;
        const float HaloPixelsPerUnit = 48f;

        static readonly Dictionary<string, Texture2D> Made = new Dictionary<string, Texture2D>();

        public static void Reset() => Made.Clear();

        public static float HaloMargin(Vector2 size) => Mathf.Clamp(size.y * 0.45f, 0.3f, 0.75f);

        public static Texture2D Face(string name, Vector2 size, Color left, Color right)
        {
            var key = $"{name}_{Key(size)}";
            if (Made.TryGetValue(key, out var made))
                return made;
            int w = Mathf.CeilToInt(size.x * FacePixelsPerUnit), h = Mathf.CeilToInt(size.y * FacePixelsPerUnit);
            var pixels = new Color[w * h];
            float inset = h * 0.13f, line = Mathf.Max(1.5f, h * 0.022f), rim = h * 0.08f;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = Distance(x, y, w, h, 1f);
                float alpha = Mathf.Clamp01(0.5f - d);
                if (alpha <= 0f)
                    continue;

                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                var color = Color.Lerp(left, right, Step(0f, 1f, u));
                color *= Mathf.Lerp(0.78f, 1.1f, v);

                color *= Mathf.Lerp(0.62f, 1f, Step(0f, rim, -d));

                float inner = -(d + inset);
                float gloss = Step(0.5f, 0.97f, v) * Step(0f, h * 0.05f, inner) * 0.3f;
                color = Color.Lerp(color, Color.white, gloss);

                float sx = (x - w * 0.24f) / (w * 0.13f), sy = (y - h * 0.8f) / (h * 0.05f);
                color = Color.Lerp(color, Color.white, Mathf.Exp(-sx * sx - sy * sy) * 0.55f);

                float ring = 1f - Step(0f, line, Mathf.Abs(d + inset));
                color = Color.Lerp(color, Color.Lerp(color, Color.white, 0.7f), ring * Mathf.Lerp(0.55f, 0.95f, v));

                color.a = alpha;
                pixels[y * w + x] = color;
            }
            return Save(key, w, h, pixels);
        }

        public static Texture2D Shape(Vector2 size)
        {
            var key = $"Shape_{Key(size)}";
            if (Made.TryGetValue(key, out var made))
                return made;
            int w = Mathf.CeilToInt(size.x * FacePixelsPerUnit * 0.5f), h = Mathf.CeilToInt(size.y * FacePixelsPerUnit * 0.5f);
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = Distance(x, y, w, h, 1f);
                float v = (y + 0.5f) / h;
                float shade = Mathf.Lerp(0.75f, 1.1f, v);
                pixels[y * w + x] = new Color(shade, shade, shade, Mathf.Clamp01(0.5f - d));
            }
            return Save(key, w, h, pixels);
        }

        public static Texture2D Halo(Vector2 size)
        {
            var key = $"Halo_{Key(size)}";
            if (Made.TryGetValue(key, out var made))
                return made;
            float margin = HaloMargin(size);
            int w = Mathf.CeilToInt((size.x + 2f * margin) * HaloPixelsPerUnit), h = Mathf.CeilToInt((size.y + 2f * margin) * HaloPixelsPerUnit);
            float pad = margin * HaloPixelsPerUnit, sigma = pad / 2.4f;
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float d = Mathf.Max(0f, Distance(x, y, w, h, pad));
                float a = Mathf.Exp(-(d / sigma) * (d / sigma));
                pixels[y * w + x] = new Color(a, a, a, a);
            }
            return Save(key, w, h, pixels);
        }

        static float Step(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        static float Distance(int x, int y, int w, int h, float pad)
        {
            float hx = w * 0.5f - pad, hy = h * 0.5f - pad;
            float r = hy;
            float px = Mathf.Abs(x + 0.5f - w * 0.5f) - (hx - r);
            float py = Mathf.Abs(y + 0.5f - h * 0.5f) - (hy - r);
            float outside = new Vector2(Mathf.Max(px, 0f), Mathf.Max(py, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(px, py), 0f) - r;
        }

        public static string Key(Vector2 size) => $"{Mathf.RoundToInt(size.x * 100)}x{Mathf.RoundToInt(size.y * 100)}";

        static Texture2D Save(string name, int w, int h, Color[] pixels)
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/Lobby", "Buttons");

            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            var path = $"{Folder}/{name}.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            var result = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (result == null)
                throw new IOException($"PillArt: {path} did not import");
            Made[name] = result;
            return result;
        }
    }
}
