using System.Collections.Generic;
using UnityEngine;

namespace IPZ.Guide
{
    /// «Полотно» однієї картки інструкції: щокадру малює світні лінії (LineRenderer) у координатах картки.
    /// Картка має розмір 2.8 × 2 одиниці (x від -1.4 до 1.4, y від -1 до 1).
    /// Ліній стільки, скільки намальовано за кадр; зайві з пулу ховаються.
    public class Sketch
    {
        public const float HalfWidth = 1.4f;
        public const float HalfHeight = 1f;

        static readonly Dictionary<Color, Material> Materials = new Dictionary<Color, Material>();

        readonly Transform root;
        readonly List<LineRenderer> pool = new List<LineRenderer>();
        readonly List<Vector3> points = new List<Vector3>();
        int used;
        Color strokeColor;
        float strokeWidth;

        public Sketch(Transform root) => this.root = root;

        public void Begin() => used = 0;

        public void End()
        {
            for (int i = used; i < pool.Count; i++)
                if (pool[i].enabled)
                    pool[i].enabled = false;
        }

        /// Почати лінію заданого кольору й товщини (у координатах картки), далі — Point(...) і Stroke().
        public void Pen(Color color, float width)
        {
            strokeColor = color;
            strokeWidth = width;
            points.Clear();
        }

        public void Point(Vector2 p) => points.Add(new Vector3(p.x, p.y, -0.02f));

        public void Stroke(bool loop = false)
        {
            if (points.Count < 2)
                return;
            var line = Next();
            line.loop = loop;
            line.positionCount = points.Count;
            line.SetPositions(points.ToArray());
            line.widthMultiplier = strokeWidth * root.lossyScale.x;
            line.sharedMaterial = MaterialFor(strokeColor);
            points.Clear();
        }

        public void Line(Color color, float width, Vector2 a, Vector2 b)
        {
            Pen(color, width);
            Point(a);
            Point(b);
            Stroke();
        }

        public void Line(Color color, float width, Vector2 a, Vector2 b, Vector2 c)
        {
            Pen(color, width);
            Point(a);
            Point(b);
            Point(c);
            Stroke();
        }

        /// Коло або дуга (від кута from до to у градусах, проти годинникової стрілки від осі x).
        public void Arc(Color color, float width, Vector2 centre, float radius, float from = 0f, float to = 360f)
        {
            Pen(color, width);
            int steps = Mathf.Max(3, Mathf.CeilToInt(Mathf.Abs(to - from) / 15f));
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(from, to, i / (float)steps) * Mathf.Deg2Rad;
                Point(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
            }
            Stroke();
        }

        public void Circle(Color color, float width, Vector2 centre, float radius) => Arc(color, width, centre, radius);

        /// Стрілка з вістрям на кінці.
        public void Arrow(Color color, float width, Vector2 from, Vector2 to)
        {
            var dir = (to - from).normalized;
            var side = new Vector2(-dir.y, dir.x);
            float head = Mathf.Min(0.18f, (to - from).magnitude * 0.45f);
            Line(color, width, from, to);
            Line(color, width, to - dir * head + side * head * 0.7f, to, to - dir * head - side * head * 0.7f);
        }

        LineRenderer Next()
        {
            if (used < pool.Count)
            {
                var existing = pool[used++];
                existing.enabled = true;
                return existing;
            }
            var go = new GameObject("Stroke");
            go.layer = root.gameObject.layer;
            go.transform.SetParent(root, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.alignment = LineAlignment.TransformZ;
            line.numCapVertices = 4;
            line.numCornerVertices = 3;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            pool.Add(line);
            used++;
            return line;
        }

        /// Неосвітлюваний матеріал кольору (з HDR-яскравістю, щоб лінії світилися з bloom), спільний для всіх карток.
        public static Material MaterialFor(Color color)
        {
            if (Materials.TryGetValue(color, out var material) && material != null)
                return material;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            material = new Material(shader) { name = "Guide " + ColorUtility.ToHtmlStringRGB(color) };
            material.SetColor("_BaseColor", color);
            material.color = color;
            // Лінію видно з обох боків (стрічка LineRenderer може бути повернута «спиною» до камери).
            if (material.HasProperty("_Cull"))
                material.SetFloat("_Cull", 0f);
            Materials[color] = material;
            return material;
        }
    }
}
