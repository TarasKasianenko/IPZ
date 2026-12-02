using System;
using IPZ.Style;
using UnityEngine;
using static IPZ.Style.ProceduralArt;

namespace IPZ.TicTacToe
{
    public static class TicTacToeArt
    {
        public const string Folder = "Assets/TicTacToe/Art";
        public const float BoardHalf = 4.8f;
        public const float BoardMargin = 0.55f;
        public const float CellHalf = 1.3f;
        public const float PieceSpan = 1.3f;

        static readonly Color BoardTop = new Color(0.965f, 0.965f, 0.975f);
        static readonly Color BoardBottom = new Color(0.89f, 0.895f, 0.91f);
        static readonly Color WoodLight = new Color(0.92f, 0.77f, 0.56f);
        static readonly Color WoodDark = new Color(0.80f, 0.60f, 0.38f);
        static readonly Color WoodSide = new Color(0.52f, 0.35f, 0.2f);
        static readonly Vector2 LightDirection = new Vector2(-0.6f, 0.8f).normalized;

        public static float BoardSpan => 2f * (BoardHalf + BoardMargin);

        public static float Cross(Vector2 p)
        {
            float outer = Mathf.Min(RoundBox(Rotate(p, 45f), new Vector2(0.47f, 0.155f), 0.05f),
                RoundBox(Rotate(p, -45f), new Vector2(0.47f, 0.155f), 0.05f));
            float inner = Mathf.Min(RoundBox(Rotate(p, 45f), new Vector2(0.335f, 0.05f), 0.03f),
                RoundBox(Rotate(p, -45f), new Vector2(0.335f, 0.05f), 0.03f));
            return Mathf.Max(outer, -inner);
        }

        public static float Nought(Vector2 p) => Mathf.Abs(p.magnitude - 0.345f) - 0.125f;

        public static Texture2D Board(float pitch)
        {
            float span = BoardSpan;
            return Render("Board", 1400, span, (p, px) =>
            {
                float board = RoundBox(p, Vector2.one * BoardHalf, 0.35f);
                float shadow = 0.42f * (1f - Step(-0.1f, 0.5f, RoundBox(p - new Vector2(0.14f, -0.2f), Vector2.one * BoardHalf, 0.35f)));
                var below = new Color(0f, 0f, 0f, shadow);

                var colour = Color.Lerp(BoardBottom, BoardTop, Mathf.InverseLerp(-BoardHalf, BoardHalf, p.y));
                colour = Shade(colour, board, Gradient(q => RoundBox(q, Vector2.one * BoardHalf, 0.35f), p), 0.12f, 0.35f);

                var cell = new Vector2(Mathf.Clamp(Mathf.Round(p.x / pitch), -1f, 1f), Mathf.Clamp(Mathf.Round(p.y / pitch), -1f, 1f)) * pitch;
                var q0 = p - cell;
                float hole = RoundBox(q0, Vector2.one * CellHalf, 0.16f);
                float tone = Mathf.Lerp(0.77f, 0.86f, Mathf.InverseLerp(-CellHalf, CellHalf, q0.y));
                tone += (Noise(p.x * 3f, p.y * 90f) - 0.5f) * 0.025f;
                var floor = new Color(tone, tone, tone * 1.01f);
                float wall = RoundBox(q0 - new Vector2(0.09f, -0.12f), Vector2.one * CellHalf, 0.16f);
                floor *= 1f - 0.32f * Step(-0.08f, 0.04f, wall);
                floor.a = 1f;
                colour = Color.Lerp(colour, floor, Step(px, -px, hole));
                colour *= 1f - 0.35f * Mathf.Exp(-(hole / 0.018f) * (hole / 0.018f));
                float lip = Mathf.Clamp01(Vector2.Dot(Gradient(q => RoundBox(q, Vector2.one * CellHalf, 0.16f), q0), new Vector2(0.6f, -0.8f)));
                colour = Color.Lerp(colour, Color.white, 0.6f * lip * Step(0.06f, 0f, hole) * Step(-px, px, hole));
                colour.a = 1f;

                return Over(colour, Step(px, -px, board), below);
            });
        }

        public static Texture2D Piece(string name, Func<Vector2, float> shape)
        {
            var sideOffset = new Vector2(0.032f, -0.048f);
            return Render(name, 360, PieceSpan, (p, px) =>
            {
                float top = shape(p);
                float side = Mathf.Min(shape(p - sideOffset), shape(p - sideOffset * 0.5f));
                var sideColour = WoodSide * Mathf.Lerp(0.85f, 1.05f, Grain(p * 2.2f));
                sideColour.a = 1f;

                var face = Color.Lerp(WoodDark, WoodLight, Grain(p));
                face = Shade(face, top, Gradient(shape, p), 0.06f, 0.5f);
                face *= Mathf.Lerp(0.5f, 1f, Step(0f, 0.02f, -top));
                face.a = 1f;

                return Over(face, Step(px, -px, top), new Color(sideColour.r, sideColour.g, sideColour.b, Step(px, -px, side)));
            });
        }

        public static Texture2D Shadow(string name, Func<Vector2, float> shape) =>
            Render(name, 160, PieceSpan, (p, px) => new Color(1f, 1f, 1f, 0.55f * (1f - Step(-0.05f, 0.1f, shape(p)))));

        public static Texture2D Halo(string name, Func<Vector2, float> shape) =>
            Render(name, 160, PieceSpan, (p, px) =>
            {
                float d = shape(p);
                float a = d < 0f ? 0.18f : Mathf.Exp(-d / 0.06f);
                return new Color(a, a, a, a);
            });

        public static Texture2D Cursor() =>
            Render("Cursor", 160, 1f, (p, px) =>
            {
                float ring = Mathf.Abs(p.magnitude - 0.33f) - 0.045f;
                float a = Mathf.Max(Step(px, -px, ring), 0.55f * Mathf.Exp(-Mathf.Max(ring, 0f) / 0.05f));
                a = Mathf.Max(a, Step(px, -px, p.magnitude - 0.07f));
                return new Color(a, a, a, a);
            });

        public static Texture2D CellGlow() =>
            Render("CellGlow", 200, 1f, (p, px) =>
            {
                float d = RoundBox(p, Vector2.one * 0.4f, 0.06f);
                float a = Mathf.Max(Mathf.Exp(-Mathf.Abs(d) / 0.025f), d < 0f ? 0.16f : 0f);
                return new Color(a, a, a, a);
            });

        public static Texture2D Line() =>
            Render("WinLine", 128, 1f, (p, px) =>
            {
                float across = Mathf.Exp(-(p.y / 0.16f) * (p.y / 0.16f));
                float core = Step(0.12f, 0.06f, Mathf.Abs(p.y));
                float along = Step(0.5f, 0.42f, Mathf.Abs(p.x));
                float a = Mathf.Clamp01(Mathf.Max(across * 0.7f, core)) * along;
                return new Color(a, a, a, a);
            });

        static Color Shade(Color colour, float d, Vector2 normal, float bevel, float strength)
        {
            float b = 1f - Step(0f, bevel, -d);
            float lit = Vector2.Dot(normal, LightDirection);
            var shaded = colour * (1f + strength * b * lit);
            shaded.a = colour.a;
            return shaded;
        }

        static float Grain(Vector2 p)
        {
            float warp = Noise(p.x * 2.5f + 7f, p.y * 2.5f) * 0.6f + Noise(p.x * 7f, p.y * 7f + 3f) * 0.25f;
            float rings = Mathf.Sin((p.y * 1.1f + p.x * 0.3f + warp * 0.4f) * 48f) * 0.5f + 0.5f;
            rings = rings * rings * rings;
            float fibre = Noise(p.x * 70f, p.y * 9f);
            return Mathf.Clamp01(0.75f - rings * 0.55f + (fibre - 0.5f) * 0.25f + (warp - 0.4f) * 0.3f);
        }

        static Vector2 Gradient(Func<Vector2, float> shape, Vector2 p)
        {
            const float e = 0.003f;
            var g = new Vector2(shape(p + new Vector2(e, 0f)) - shape(p - new Vector2(e, 0f)),
                shape(p + new Vector2(0f, e)) - shape(p - new Vector2(0f, e)));
            return g.sqrMagnitude > 1e-12f ? g.normalized : Vector2.zero;
        }

        static Texture2D Render(string name, int size, float span, Func<Vector2, float, Color> pixel) =>
            ProceduralArt.Render(Folder, name, size, size, span, pixel);
    }
}
