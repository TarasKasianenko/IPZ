using IPZ.Style;
using UnityEngine;
using static IPZ.Style.ProceduralArt;

namespace IPZ.Shooter
{
    public static class ShooterArt
    {
        public const string Folder = "Assets/Shooter/Art";

        public static Texture2D Stars(string name, float density, float brightness, bool nebula) =>
            Render(Folder, name, 512, 512, 1f, (p, px) =>
            {
                var colour = new Color(0f, 0f, 0f, 0f);
                if (nebula)
                {
                    float n = Tile(p, 3f) * 0.6f + Tile(p, 7f) * 0.4f;
                    float cloud = Step(0.45f, 0.85f, n);
                    colour = WithAlpha(Color.Lerp(ZutColors.Blue, ZutColors.Green, Tile(p + Vector2.one * 0.3f, 2f)) * 0.5f, cloud * 0.35f);
                }
                int cells = 40;
                var grid = (p + Vector2.one * 0.5f) * cells;
                int cx = Mathf.FloorToInt(grid.x), cy = Mathf.FloorToInt(grid.y);
                float h = Hash(cx % cells, cy % cells);
                if (h > 1f - density)
                {
                    var offset = new Vector2(Hash(cy, cx) - 0.5f, Hash(cx + 7, cy + 3) - 0.5f) * 0.6f;
                    var local = grid - new Vector2(cx + 0.5f, cy + 0.5f) - offset;
                    float star = Mathf.Exp(-local.sqrMagnitude * 30f) * brightness * (0.5f + 0.5f * Hash(cx + 1, cy));
                    colour = Over(new Color(0.85f, 0.92f, 1f, 1f), Mathf.Clamp01(star), colour);
                }
                return colour;
            }, TextureWrapMode.Repeat);

        static float Tile(Vector2 p, float scale)
        {
            var q = (p + Vector2.one * 0.5f) * scale;
            float a = Noise(q.x, q.y), b = Noise(q.x - scale, q.y), c = Noise(q.x, q.y - scale), d = Noise(q.x - scale, q.y - scale);
            float u = q.x / scale, v = q.y / scale;
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        public static Texture2D Ship(string name, Color colour) =>
            Render(Folder, name, 256, 256, 1.4f, (p, px) =>
            {
                float hull = Mathf.Max(Segment(p, new Vector2(0f, -0.35f), new Vector2(0f, 0.5f), 0.13f), -p.y - 0.45f);
                float wings = Polygon(p, new Vector2(0f, 0.15f), new Vector2(0.62f, -0.35f), new Vector2(0.5f, -0.48f), new Vector2(0f, -0.25f),
                    new Vector2(-0.5f, -0.48f), new Vector2(-0.62f, -0.35f));
                float fins = Mathf.Min(Segment(p, new Vector2(0.55f, -0.42f), new Vector2(0.6f, -0.1f), 0.045f),
                    Segment(p, new Vector2(-0.55f, -0.42f), new Vector2(-0.6f, -0.1f), 0.045f));
                float body = Mathf.Min(hull, Mathf.Min(wings, fins));
                float cockpit = (new Vector2(p.x * 1.6f, p.y - 0.12f)).magnitude - 0.11f;

                var c = Color.Lerp(colour * 0.55f, Color.Lerp(colour, Color.white, 0.25f), Step(-0.6f, 0.5f, p.y - Mathf.Abs(p.x) * 0.6f));
                c = Color.Lerp(c, Color.white, Step(0.03f, 0f, Mathf.Abs(p.x)) * Step(-0.3f, 0.4f, p.y) * 0.5f);
                c = Color.Lerp(c, Color.Lerp(colour, Color.black, 0.5f), Step(-0.025f, 0f, body));
                var glass = Color.Lerp(new Color(0.75f, 0.95f, 1f), new Color(0.2f, 0.45f, 0.8f), Step(0.2f, 0.05f, p.y));
                c = Color.Lerp(c, glass, Fill(cockpit, px));
                c.a = 1f;
                return WithAlpha(c, Fill(body, px));
            });

        public static Texture2D Enemy(string name, int type, Color colour) =>
            Render(Folder, name, 192, 192, 1f, (p, px) =>
            {
                var q = new Vector2(Mathf.Abs(p.x), p.y);
                float shape;
                switch (type)
                {
                    case 0:
                        shape = Mathf.Min(RoundBox(p - new Vector2(0f, 0.02f), new Vector2(0.24f, 0.16f), 0.12f),
                            Mathf.Min(Segment(q, new Vector2(0.18f, -0.05f), new Vector2(0.38f, -0.3f), 0.05f),
                                Segment(q, new Vector2(0.15f, 0.12f), new Vector2(0.3f, 0.32f), 0.04f)));
                        break;
                    case 1:
                        shape = Mathf.Min((p - new Vector2(0f, 0.08f)).magnitude - 0.24f,
                            Mathf.Min(Segment(q, new Vector2(0.12f, -0.05f), new Vector2(0.16f, -0.36f), 0.05f),
                                Mathf.Min(Segment(q, new Vector2(0f, -0.05f), new Vector2(0f, -0.38f), 0.05f),
                                    Segment(q, new Vector2(0.2f, 0.05f), new Vector2(0.42f, -0.12f), 0.06f))));
                        break;
                    default:
                        shape = Mathf.Min(Polygon(q, new Vector2(0f, 0.36f), new Vector2(0.3f, 0.2f), new Vector2(0.46f, -0.08f),
                                new Vector2(0.3f, -0.3f), new Vector2(0f, -0.2f)),
                            Segment(q, new Vector2(0.28f, 0.2f), new Vector2(0.42f, 0.42f), 0.04f));
                        break;
                }
                float eyes = (q - new Vector2(type == 2 ? 0.13f : 0.1f, type == 1 ? 0.1f : 0.05f)).magnitude - (type == 2 ? 0.065f : 0.055f);
                var c = Color.Lerp(colour * 0.6f, Color.Lerp(colour, Color.white, 0.3f), Step(-0.4f, 0.35f, p.y));
                c = Color.Lerp(c, colour * 0.35f, Step(-0.03f, 0f, shape));
                c = Color.Lerp(c, Color.white, Fill(eyes, px));
                c = Color.Lerp(c, ZutColors.Night, Fill((q - new Vector2(type == 2 ? 0.14f : 0.11f, type == 1 ? 0.09f : 0.04f)).magnitude - 0.028f, px));
                c.a = 1f;
                return WithAlpha(c, Fill(shape, px));
            });

        public static Texture2D Bolt(string name) =>
            Render(Folder, name, 64, 192, 0.34f, (p, px) =>
            {
                float d = Segment(p, new Vector2(0f, -0.38f), new Vector2(0f, 0.38f), 0.05f);
                float a = Mathf.Max(Fill(d, px), Mathf.Exp(-Mathf.Max(d, 0f) / 0.04f) * 0.7f);
                return new Color(a, a, a, a);
            });

        public static Texture2D Orb(string name) =>
            Render(Folder, name, 96, 96, 1f, (p, px) =>
            {
                float r = p.magnitude;
                float a = Mathf.Max(Fill(r - 0.18f, px), Mathf.Exp(-Mathf.Max(r - 0.18f, 0f) / 0.08f) * 0.8f) * Step(0.5f, 0.4f, r);
                float core = Fill(r - 0.08f, px);
                return new Color(Mathf.Lerp(a, 1f, core), Mathf.Lerp(a, 1f, core), Mathf.Lerp(a, 1f, core), a);
            });

        public static Texture2D Ring(string name) =>
            Render(Folder, name, 256, 256, 1f, (p, px) =>
            {
                float r = p.magnitude;
                float shell = Mathf.Exp(-Mathf.Abs(r - 0.42f) / 0.03f) + 0.18f * Step(0.44f, 0.2f, r);
                float hex = Mathf.Abs(Mathf.Sin(Mathf.Atan2(p.y, p.x) * 3f + r * 20f)) * 0.15f * Step(0.44f, 0.3f, r);
                float a = Mathf.Clamp01(shell + hex) * Step(0.5f, 0.46f, r);
                return new Color(a, a, a, a);
            });

        public static Texture2D Beam(string name) =>
            Render(Folder, name, 128, 64, 1f, (p, px) =>
            {
                float across = Mathf.Abs(p.x) * 2f;
                float a = Mathf.Max(Mathf.Exp(-across * across * 6f), Step(0.35f, 0.15f, across));
                return new Color(a, a, a, a);
            }, TextureWrapMode.Clamp);

        public static Texture2D Bar(string name) =>
            Render(Folder, name, 128, 16, 1f, (p, px) => new Color(1f, 1f, 1f, 1f));

        static float Polygon(Vector2 p, params Vector2[] v)
        {
            float d = (p - v[0]).sqrMagnitude;
            float sign = 1f;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                var e = v[j] - v[i];
                var w = p - v[i];
                var b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, b.sqrMagnitude);
                bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
                if ((c1 && c2 && c3) || (!c1 && !c2 && !c3))
                    sign = -sign;
            }
            return sign * Mathf.Sqrt(d);
        }
    }
}
