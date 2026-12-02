using System;
using IPZ.Style;
using UnityEngine;
using static IPZ.Style.ProceduralArt;

namespace IPZ.Slingshot
{
    public static class SlingshotArt
    {
        public const string Folder = "Assets/Slingshot/Art";
        public static readonly Vector2 ForkSize = new Vector2(1.6f, 3.4f);

        static readonly Color WoodLight = new Color(0.86f, 0.66f, 0.42f);
        static readonly Color WoodDark = new Color(0.62f, 0.42f, 0.24f);
        static readonly Color Bark = new Color(0.36f, 0.22f, 0.12f);

        public static Texture2D Sky(float width, float height) =>
            ProceduralArt.Render(Folder, "Sky", 1024, Mathf.RoundToInt(1024 * height / width), width, (p, px) =>
            {
                float v = Mathf.InverseLerp(-height * 0.5f, height * 0.5f, p.y);
                var colour = Color.Lerp(Color.Lerp(ZutColors.Deep, ZutColors.Blue, 0.35f), ZutColors.Night, Mathf.Pow(v, 0.7f));
                float horizon = Mathf.Exp(-Mathf.Pow((p.y + 3.6f) / 2.2f, 2f));
                colour = Color.Lerp(colour, Color.Lerp(ZutColors.Blue, ZutColors.Green, 0.35f), horizon * 0.35f);

                float star = Hash(Mathf.FloorToInt(p.x * 9f), Mathf.FloorToInt(p.y * 9f));
                if (star > 0.985f && v > 0.35f)
                {
                    var cell = new Vector2(Mathf.Repeat(p.x * 9f, 1f) - 0.5f, Mathf.Repeat(p.y * 9f, 1f) - 0.5f);
                    float glow = Mathf.Exp(-cell.sqrMagnitude * 60f) * (star - 0.985f) / 0.015f;
                    colour = Color.Lerp(colour, Color.white, glow * v);
                }

                float far = -3.9f + Mathf.Sin(p.x * 0.35f + 1.3f) * 0.7f + Mathf.Sin(p.x * 0.9f) * 0.25f;
                float near = -4.5f + Mathf.Sin(p.x * 0.5f - 0.4f) * 0.5f + Noise(p.x * 1.5f, 0f) * 0.4f;
                colour = Color.Lerp(colour, Color.Lerp(ZutColors.Night, ZutColors.Navy, 0.45f), Fill(p.y - far, px));
                colour = Color.Lerp(colour, Color.Lerp(ZutColors.Night, ZutColors.Deep, 0.6f), Fill(p.y - near, px));
                colour.a = 1f;
                return colour;
            });

        public static Texture2D Ground(float width, float height) =>
            ProceduralArt.Render(Folder, "Ground", 1024, Mathf.RoundToInt(1024 * height / width), width, (p, px) =>
            {
                float top = height * 0.5f;
                float depth = top - p.y;
                var soil = Color.Lerp(new Color(0.16f, 0.12f, 0.1f), new Color(0.08f, 0.06f, 0.06f), Mathf.Clamp01(depth / height));
                soil *= 0.85f + 0.3f * Noise(p.x * 6f, p.y * 6f);
                float blade = Noise(p.x * 18f, 3f) * 0.12f;
                float grass = Fill(depth - 0.22f - blade, px);
                var turf = Color.Lerp(ZutColors.Green, Color.Lerp(ZutColors.Green, Color.white, 0.3f), Step(0.12f, 0f, depth));
                var colour = Color.Lerp(soil, turf, grass);
                colour.a = 1f;
                return colour;
            });

        public static Texture2D Wood(string name, Vector2 size) =>
            Block(name, size, p =>
            {
                float warp = Noise(p.x * 1.2f, p.y * 6f) * 0.6f;
                float rings = Mathf.Sin((p.y * 9f + warp * 2f + Noise(p.x * 0.6f, 1f) * 3f) * 3.2f) * 0.5f + 0.5f;
                float fibre = Noise(p.x * 30f, p.y * 140f);
                return Color.Lerp(WoodDark, WoodLight, Mathf.Clamp01(0.85f - rings * rings * 0.6f + (fibre - 0.5f) * 0.35f));
            }, 0.07f, 0.35f, true);

        public static Texture2D Stone(string name, Vector2 size) =>
            Block(name, size, p =>
            {
                float n = Noise(p.x * 5f, p.y * 5f) * 0.6f + Noise(p.x * 17f, p.y * 17f) * 0.4f;
                var c = Color.Lerp(new Color(0.42f, 0.45f, 0.52f), new Color(0.66f, 0.69f, 0.75f), n);
                float crack = Mathf.Abs(Noise(p.x * 3f + 5f, p.y * 3f) - 0.5f);
                return Color.Lerp(c * 0.6f, c, Step(0f, 0.03f, crack));
            }, 0.09f, 0.45f, false);

        public static Texture2D Glass(string name, Vector2 size) =>
            Block(name, size, p =>
            {
                var c = new Color(0.62f, 0.88f, 1f, 0.55f);
                float streak = Mathf.Repeat(p.x * 0.8f + p.y * 1.6f, 1f);
                float shine = Step(0.1f, 0.14f, streak) * Step(0.26f, 0.22f, streak) + Step(0.32f, 0.34f, streak) * Step(0.4f, 0.38f, streak) * 0.6f;
                c = Color.Lerp(c, new Color(1f, 1f, 1f, 0.85f), shine * 0.6f);
                return c;
            }, 0.06f, 0.6f, false);

        static Texture2D Block(string name, Vector2 size, Func<Vector2, Color> material, float bevel, float strength, bool rounded)
        {
            int width = size.x >= size.y ? 512 : Mathf.RoundToInt(512 * size.x / size.y);
            int height = Mathf.RoundToInt(width * size.y / size.x);
            return ProceduralArt.Render(Folder, name, width, height, size.x, (p, px) =>
            {
                var half = size * 0.5f;
                float radius = rounded ? Mathf.Min(half.x, half.y) * 0.45f : 0.06f;
                float d = RoundBox(p, half - Vector2.one * px, radius);
                var c = material(p);
                float edge = 1f - Step(0f, bevel, -d);
                var light = Vector2.Dot(EdgeNormal(p, half), new Vector2(-0.55f, 0.83f));
                var lit = c * (1f + strength * edge * light);
                lit.a = c.a + edge * 0.3f;
                var outline = Color.Lerp(lit, Color.black, 0.45f * Step(-0.03f, 0f, d));
                outline.a = Mathf.Max(lit.a, 0.9f * Step(-0.03f, 0f, d));
                return WithAlpha(outline, outline.a * Fill(d, px));
            });
        }

        static Vector2 EdgeNormal(Vector2 p, Vector2 half)
        {
            float toSide = half.x - Mathf.Abs(p.x), toTop = half.y - Mathf.Abs(p.y);
            return toSide < toTop ? new Vector2(Mathf.Sign(p.x), 0f) : new Vector2(0f, Mathf.Sign(p.y));
        }

        public static Texture2D Target() =>
            ProceduralArt.Render(Folder, "Target", 256, 256, 1f, (p, px) =>
            {
                float r = p.magnitude;
                int band = Mathf.FloorToInt(r / 0.1f);
                var colour = band % 2 == 0 ? ZutColors.Red : Color.white;
                if (r < 0.1f)
                    colour = ZutColors.Red;
                float shade = Mathf.Lerp(1.15f, 0.75f, Mathf.InverseLerp(0.45f, -0.45f, p.y + p.x * 0.4f) * 0.5f + r);
                colour *= shade;
                float rim = Step(0.44f, 0.47f, r);
                colour = Color.Lerp(colour, ZutColors.Navy, rim);
                float gloss = Mathf.Exp(-((p - new Vector2(-0.14f, 0.18f)).sqrMagnitude) / 0.01f) * 0.5f;
                colour = Color.Lerp(colour, Color.white, gloss);
                return WithAlpha(colour, Fill(r - 0.49f, px));
            });

        public static Texture2D Ball() =>
            ProceduralArt.Render(Folder, "Ball", 256, 256, 1f, (p, px) =>
            {
                float r = p.magnitude / 0.49f;
                var normal = new Vector3(p.x / 0.49f, p.y / 0.49f, Mathf.Sqrt(Mathf.Max(0f, 1f - r * r)));
                float diffuse = Mathf.Clamp01(Vector3.Dot(normal, new Vector3(-0.45f, 0.6f, 0.66f).normalized));
                float spec = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(normal, new Vector3(-0.3f, 0.45f, 0.84f).normalized)), 40f);
                float v = 0.35f + 0.65f * diffuse;
                var colour = new Color(v, v, v) + Color.white * spec * 0.8f;
                float band = Step(0.05f, 0.02f, Mathf.Abs(Rotate(p, 30f).y)) * 0.25f;
                colour = Color.Lerp(colour, Color.white, band);
                return WithAlpha(colour, Fill(p.magnitude - 0.49f, px));
            });

        public static Texture2D Fork() =>
            ProceduralArt.Render(Folder, "Fork", 320, 680, ForkSize.x, (p, px) =>
            {
                float trunk = Segment(p, new Vector2(0f, -1.75f), new Vector2(0f, -0.15f), 0.17f);
                float left = Segment(p, new Vector2(0f, -0.2f), new Vector2(-0.38f, 1.48f), 0.13f);
                float right = Segment(p, new Vector2(0f, -0.2f), new Vector2(0.38f, 1.48f), 0.13f);
                float d = Mathf.Min(trunk, Mathf.Min(left, right));
                float grain = Noise(p.x * 14f, p.y * 2f);
                var colour = Color.Lerp(WoodDark, WoodLight, 0.35f + 0.45f * grain);
                colour *= Mathf.Lerp(1.15f, 0.65f, Step(-0.12f, 0.02f, d + Mathf.Clamp(p.x, -0.2f, 0.2f) * 0.5f));
                colour = Color.Lerp(colour, Bark, Step(-0.035f, 0f, d) * 0.8f);
                float wrap = Mathf.Abs(p.y - 1.3f) < 0.09f || Mathf.Abs(p.y - 1.12f) < 0.05f ? 1f : 0f;
                colour = Color.Lerp(colour, new Color(0.25f, 0.12f, 0.1f), wrap * Step(0f, -0.02f, Mathf.Min(left, right)));
                return WithAlpha(colour, Fill(d, px));
            });

        public static Texture2D Soft(string name) =>
            ProceduralArt.Render(Folder, name, 96, 96, 1f, (p, px) =>
            {
                float r = p.magnitude;
                float a = Mathf.Max(Fill(r - 0.3f, px), Mathf.Exp(-Mathf.Max(r - 0.3f, 0f) / 0.06f) * 0.6f);
                a *= Step(0.5f, 0.42f, r);
                return new Color(a, a, a, a);
            });

        public static Texture2D Cursor() =>
            ProceduralArt.Render(Folder, "Cursor", 160, 160, 1f, (p, px) =>
            {
                float ring = Mathf.Abs(p.magnitude - 0.33f) - 0.045f;
                float a = Mathf.Max(Fill(ring, px), 0.55f * Mathf.Exp(-Mathf.Max(ring, 0f) / 0.05f));
                a = Mathf.Max(a, Fill(p.magnitude - 0.07f, px));
                return new Color(a, a, a, a);
            });
    }
}
