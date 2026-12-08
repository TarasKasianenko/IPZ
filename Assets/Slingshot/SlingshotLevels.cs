using System.Collections.Generic;
using UnityEngine;

namespace IPZ.Slingshot
{
    /// Матеріал блока: визначає колір, щільність (масу) і міцність.
    public enum BlockMaterial { Wood, Glass, Stone }

    /// Один елемент фортеці: блок або ціль. Координати локальні відносно центру фортеці,
    /// де x = 0 — середина фортеці, y = 0 — рівень землі. Для лівого гравця макет віддзеркалюється.
    public struct FortPiece
    {
        public bool IsTarget;
        public BlockMaterial Material;
        public Vector2 Centre;
        public Vector2 Size;   // для цілі використовується лише Size.x як діаметр

        public static FortPiece Block(BlockMaterial material, float x, float y, float width, float height) =>
            new FortPiece { Material = material, Centre = new Vector2(x, y), Size = new Vector2(width, height) };

        public static FortPiece Target(float x, float y) =>
            new FortPiece { IsTarget = true, Centre = new Vector2(x, y), Size = Vector2.one * TargetDiameter };

        public const float TargetDiameter = 0.84f;
    }

    /// Набір макетів фортець. На початку матчу обирається один макет, і обидва гравці
    /// отримують однакову (дзеркальну) фортецю, щоб гра була чесною.
    public static class SlingshotLevels
    {
        // Невеликий зазор між блоками, щоб фізика не «виштовхувала» їх один з одного на старті.
        const float Gap = 0.02f;
        const float Post = 0.3f;    // товщина стовпчика
        const float Plank = 0.3f;   // товщина дошки
        const float Radius = FortPiece.TargetDiameter * 0.5f;

        public static string[] Names => new[] { "Dwie wieże", "Piramida", "Wieża" };
        public static int Count => Names.Length;

        public static List<FortPiece> Build(int index)
        {
            var pieces = new List<FortPiece>();
            switch (index % Count)
            {
                case 0: TwoTowers(pieces); break;
                case 1: Pyramid(pieces); break;
                default: Tower(pieces); break;
            }
            return pieces;
        }

        /// Каркас «два стовпчики + дошка зверху». Повертає висоту верху дошки,
        /// щоб на неї можна було поставити наступний поверх.
        static float Frame(List<FortPiece> p, float x, float y, float width, float height, BlockMaterial material)
        {
            float postX = width * 0.5f - Post * 0.5f;
            p.Add(FortPiece.Block(material, x - postX, y + height * 0.5f, Post, height));
            p.Add(FortPiece.Block(material, x + postX, y + height * 0.5f, Post, height));
            float top = y + height + Gap;
            p.Add(FortPiece.Block(material, x, top + Plank * 0.5f, width + 0.2f, Plank));
            return top + Plank + Gap;
        }

        /// Плоска плита-фундамент. Жодна ціль не повинна стояти просто на землі: дотик до землі
        /// означає «ціль збита», тому цілі першого поверху ставляться на таку плиту.
        static float Slab(List<FortPiece> p, float x, float width, BlockMaterial material)
        {
            p.Add(FortPiece.Block(material, x, Plank * 0.5f, width, Plank));
            return Plank + Gap;
        }

        // Ціль, що стоїть на поверхні висоти y (центр на радіус вище).
        static void Target(List<FortPiece> p, float x, float y) => p.Add(FortPiece.Target(x, y + Radius + Gap));

        // Квадратний ящик розміром size, що стоїть на висоті y.
        static float Box(List<FortPiece> p, float x, float y, float size, BlockMaterial material)
        {
            p.Add(FortPiece.Block(material, x, y + size * 0.5f, size, size));
            return y + size + Gap;
        }

        /// Макет 1: дерев'яний каркас із ціллю всередині, скляний поверх із ціллю нагорі
        /// і окрема кам'яна тумба з третьою ціллю збоку.
        static void TwoTowers(List<FortPiece> p)
        {
            float slab = Slab(p, 0.4f, 2.8f, BlockMaterial.Stone);
            float floor1 = Frame(p, 0.4f, slab, 2.4f, 1.5f, BlockMaterial.Wood);
            Target(p, 0.4f, slab);
            float floor2 = Frame(p, 0.4f, floor1, 1.8f, 1.3f, BlockMaterial.Glass);
            Target(p, 0.4f, floor2);
            float pillar = Box(p, -1.9f, 0f, 0.9f, BlockMaterial.Stone);
            pillar = Box(p, -1.9f, pillar, 0.9f, BlockMaterial.Wood);
            Target(p, -1.9f, pillar);
        }

        /// Макет 2: ряд ящиків, кам'яна плита, на ній цілі між ящиками і скляна «шапка» з ціллю.
        static void Pyramid(List<FortPiece> p)
        {
            const float size = 0.9f;
            for (int i = -2; i <= 2; i++)
                Box(p, i * (size + Gap), 0f, size, BlockMaterial.Wood);
            float slab = size + Gap;
            p.Add(FortPiece.Block(BlockMaterial.Stone, 0f, slab + Plank * 0.5f, 4.7f, Plank));
            float level2 = slab + Plank + Gap;
            Target(p, -1.5f, level2);
            Box(p, -0.5f, level2, size, BlockMaterial.Glass);
            Box(p, 0.5f, level2, size, BlockMaterial.Glass);
            Target(p, 1.5f, level2);
            float cap = level2 + size + Gap;
            p.Add(FortPiece.Block(BlockMaterial.Wood, 0f, cap + Plank * 0.5f, 2.2f, Plank));
            Target(p, 0f, cap + Plank + Gap);
        }

        /// Макет 3: висока вежа з трьох поверхів різних матеріалів, ціль на кожному рівні.
        static void Tower(List<FortPiece> p)
        {
            float slab = Slab(p, 0f, 2.3f, BlockMaterial.Stone);
            float floor1 = Frame(p, 0f, slab, 1.9f, 1.4f, BlockMaterial.Stone);
            Target(p, 0f, slab);
            float floor2 = Frame(p, 0f, floor1, 1.9f, 1.4f, BlockMaterial.Wood);
            Target(p, 0f, floor1);
            float floor3 = Frame(p, 0f, floor2, 1.5f, 1.1f, BlockMaterial.Glass);
            Target(p, 0f, floor3);
        }
    }
}
