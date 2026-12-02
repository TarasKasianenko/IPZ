using System.Collections.Generic;
using UnityEngine;

namespace IPZ.Slingshot
{
    public enum PieceKind { Wood, Glass, Stone, Target }

    public struct Piece
    {
        public PieceKind Kind;
        public Vector2 Centre;
        public Vector2 Size;
        public float Angle;
    }

    public static class SlingshotLevels
    {
        public const float Ground = -5.2f;
        public const float Plank = 0.35f;
        public const float TargetRadius = 0.45f;

        public static int Count => All.Length;

        static readonly System.Func<List<Piece>>[] All = { One, Two, Three };

        public static List<Piece> Build(int index) => All[index]();

        static List<Piece> One()
        {
            var l = new List<Piece>();
            float top = Post(l, 4f, Ground, 2.2f, PieceKind.Wood);
            Post(l, 6.4f, Ground, 2.2f, PieceKind.Wood);
            float deck = Beam(l, 5.2f, top, 3.2f, PieceKind.Wood);
            Target(l, 5.2f, deck);
            Target(l, 5.2f, Ground);
            float box = Box(l, 9f, Ground, 1f, PieceKind.Stone);
            Target(l, 9f, box);
            return l;
        }

        static List<Piece> Two()
        {
            var l = new List<Piece>();
            float floor1 = Post(l, 3.4f, Ground, 2f, PieceKind.Wood);
            Post(l, 5.6f, Ground, 2f, PieceKind.Wood);
            floor1 = Beam(l, 4.5f, floor1, 3f, PieceKind.Wood);
            float floor2 = Post(l, 3.75f, floor1, 1.6f, PieceKind.Glass);
            Post(l, 5.25f, floor1, 1.6f, PieceKind.Glass);
            floor2 = Beam(l, 4.5f, floor2, 2.2f, PieceKind.Glass);
            Target(l, 4.5f, floor2);
            Target(l, 4.5f, floor1);
            Target(l, 4.5f, Ground);

            float stack = Box(l, 8.8f, Ground, 1f, PieceKind.Stone);
            stack = Box(l, 8.8f, stack, 1f, PieceKind.Wood);
            Target(l, 8.8f, stack);
            return l;
        }

        static List<Piece> Three()
        {
            var l = new List<Piece>();
            float wall = Post(l, 3.2f, Ground, 2.6f, PieceKind.Stone, 0.6f);
            Post(l, 6f, Ground, 2.6f, PieceKind.Wood);
            Post(l, 8.8f, Ground, 2.6f, PieceKind.Stone, 0.6f);
            float roof = Beam(l, 6f, wall, 6.3f, PieceKind.Wood);
            Target(l, 4.6f, Ground);
            Target(l, 7.4f, Ground);

            float upper = Post(l, 4.4f, roof, 1.5f, PieceKind.Glass);
            Post(l, 7.6f, roof, 1.5f, PieceKind.Glass);
            float top = Beam(l, 6f, upper, 4.2f, PieceKind.Glass);
            Target(l, 6f, roof);
            Target(l, 6f, top);
            return l;
        }

        static float Post(List<Piece> l, float x, float bottom, float height, PieceKind kind, float thickness = Plank)
        {
            l.Add(new Piece { Kind = kind, Centre = new Vector2(x, bottom + height * 0.5f), Size = new Vector2(height, thickness), Angle = 90f });
            return bottom + height;
        }

        static float Beam(List<Piece> l, float x, float bottom, float length, PieceKind kind)
        {
            l.Add(new Piece { Kind = kind, Centre = new Vector2(x, bottom + Plank * 0.5f), Size = new Vector2(length, Plank) });
            return bottom + Plank;
        }

        static float Box(List<Piece> l, float x, float bottom, float size, PieceKind kind)
        {
            l.Add(new Piece { Kind = kind, Centre = new Vector2(x, bottom + size * 0.5f), Size = Vector2.one * size });
            return bottom + size;
        }

        static void Target(List<Piece> l, float x, float bottom)
        {
            l.Add(new Piece { Kind = PieceKind.Target, Centre = new Vector2(x, bottom + TargetRadius), Size = Vector2.one * TargetRadius * 2f });
        }
    }
}
