using System.Collections.Generic;
using UnityEngine;

namespace IPZ
{
    /// Будує об'ємні меші «видавлюванням» плоского контуру вздовж осі Z (призми).
    /// Так робляться заокруглені кнопки меню і фігури-снаряди (трикутник, зірка) у грі «Proca».
    public static class PrismMesh
    {
        /// Видавлює замкнений контур на глибину depth. Контур задається проти годинникової стрілки
        /// (якщо дивитися з боку камери, тобто з -Z), може бути увігнутим (наприклад зірка).
        /// Передня грань лежить у z = -depth/2 (ближче до камери), задня в z = +depth/2.
        public static Mesh Extrude(IReadOnlyList<Vector2> outline, float depth, string name = "Prism")
        {
            int n = outline.Count;
            float front = -depth * 0.5f, back = depth * 0.5f;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            // Межі контуру потрібні лише для UV, щоб текстура (якщо буде) лягала на всю грань.
            var min = outline[0];
            var max = outline[0];
            foreach (var p in outline)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            var extent = Vector2.Max(max - min, Vector2.one * 1e-4f);

            // Передня грань: окремі вершини з нормаллю до камери (-Z), трикутники з розбиття контуру.
            var cap = Triangulate(outline);
            for (int i = 0; i < n; i++)
            {
                vertices.Add(new Vector3(outline[i].x, outline[i].y, front));
                normals.Add(Vector3.back);
                uvs.Add(new Vector2((outline[i].x - min.x) / extent.x, (outline[i].y - min.y) / extent.y));
            }
            // Порядок вершин обрано так, щоб грань була видимою з боку камери (Unity відсікає зворотні грані).
            for (int i = 0; i < cap.Count; i += 3)
            {
                triangles.Add(cap[i]);
                triangles.Add(cap[i + 2]);
                triangles.Add(cap[i + 1]);
            }

            // Задня грань: те саме, але з нормаллю +Z і зворотним порядком обходу.
            int backStart = vertices.Count;
            for (int i = 0; i < n; i++)
            {
                vertices.Add(new Vector3(outline[i].x, outline[i].y, back));
                normals.Add(Vector3.forward);
                uvs.Add(new Vector2((outline[i].x - min.x) / extent.x, (outline[i].y - min.y) / extent.y));
            }
            for (int i = 0; i < cap.Count; i += 3)
            {
                triangles.Add(backStart + cap[i]);
                triangles.Add(backStart + cap[i + 1]);
                triangles.Add(backStart + cap[i + 2]);
            }

            // Бокові стінки: кожне ребро контуру стає прямокутником із власною пласкою нормаллю,
            // тому грані фігури мають чітке освітлення, як у справжнього бруска.
            for (int i = 0; i < n; i++)
            {
                var a = outline[i];
                var b = outline[(i + 1) % n];
                var edge = b - a;
                var normal = new Vector3(edge.y, -edge.x, 0f).normalized;
                int s = vertices.Count;
                vertices.Add(new Vector3(a.x, a.y, front));
                vertices.Add(new Vector3(b.x, b.y, front));
                vertices.Add(new Vector3(b.x, b.y, back));
                vertices.Add(new Vector3(a.x, a.y, back));
                for (int k = 0; k < 4; k++)
                    normals.Add(normal);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(1f, 0f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(0f, 1f));
                triangles.Add(s);
                triangles.Add(s + 1);
                triangles.Add(s + 2);
                triangles.Add(s);
                triangles.Add(s + 2);
                triangles.Add(s + 3);
            }

            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// Контур прямокутника із заокругленими кутами (для кнопок-«пігулок»), проти годинникової стрілки.
        public static Vector2[] RoundedRect(float width, float height, float radius, int segmentsPerCorner = 8)
        {
            radius = Mathf.Min(radius, Mathf.Min(width, height) * 0.5f);
            float hx = width * 0.5f - radius, hy = height * 0.5f - radius;
            // Центри чотирьох дуг: правий верхній, лівий верхній, лівий нижній, правий нижній.
            var centres = new[] { new Vector2(hx, hy), new Vector2(-hx, hy), new Vector2(-hx, -hy), new Vector2(hx, -hy) };
            var points = new List<Vector2>();
            for (int corner = 0; corner < 4; corner++)
            {
                for (int s = 0; s <= segmentsPerCorner; s++)
                {
                    float angle = (corner * 90f + 90f * s / segmentsPerCorner) * Mathf.Deg2Rad;
                    points.Add(centres[corner] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
                }
            }
            return points.ToArray();
        }

        /// Правильний многокутник (трикутник, шестикутник…) з центром у нулі.
        public static Vector2[] Regular(int sides, float radius, float startDegrees = 90f)
        {
            var points = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = (startDegrees + 360f * i / sides) * Mathf.Deg2Rad;
                points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            return points;
        }

        /// Зірка з заданою кількістю променів: вершини по черзі на зовнішньому й внутрішньому радіусі.
        public static Vector2[] Star(int rays, float outer, float inner)
        {
            var points = new Vector2[rays * 2];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = (90f + 180f * i / rays) * Mathf.Deg2Rad;
                float r = i % 2 == 0 ? outer : inner;
                points[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
            }
            return points;
        }

        /// Розбиття простого (не самоперетинного) многокутника на трикутники методом «відрізання вух».
        /// Повертає трійки індексів вершин контуру.
        static List<int> Triangulate(IReadOnlyList<Vector2> outline)
        {
            var result = new List<int>();
            var remaining = new List<int>();
            for (int i = 0; i < outline.Count; i++)
                remaining.Add(i);

            // Захист від нескінченного циклу на виродженому контурі.
            int guard = outline.Count * outline.Count;
            while (remaining.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < remaining.Count; i++)
                {
                    int prev = remaining[(i + remaining.Count - 1) % remaining.Count];
                    int curr = remaining[i];
                    int next = remaining[(i + 1) % remaining.Count];
                    if (!IsEar(outline, remaining, prev, curr, next))
                        continue;
                    result.Add(prev);
                    result.Add(curr);
                    result.Add(next);
                    remaining.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped)
                    break;
            }
            if (remaining.Count == 3)
            {
                result.Add(remaining[0]);
                result.Add(remaining[1]);
                result.Add(remaining[2]);
            }
            return result;
        }

        // «Вухо» — опукла вершина, у трикутник якої не потрапляє жодна інша вершина контуру.
        static bool IsEar(IReadOnlyList<Vector2> p, List<int> remaining, int prev, int curr, int next)
        {
            var a = p[prev];
            var b = p[curr];
            var c = p[next];
            if (Cross(b - a, c - b) <= 0f)
                return false;
            foreach (int i in remaining)
            {
                if (i == prev || i == curr || i == next)
                    continue;
                if (InTriangle(p[i], a, b, c))
                    return false;
            }
            return true;
        }

        static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
            Cross(b - a, p - a) >= 0f && Cross(c - b, p - b) >= 0f && Cross(a - c, p - c) >= 0f;
    }
}
