using UnityEngine;

namespace IPZ.Lobby
{
    public class DepthCursor : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] Renderer dot;
        [SerializeField] MeshFilter ring;
        [SerializeField] float ringRadius = 0.6f;
        [SerializeField] float ringWidth = 0.07f;
        [SerializeField] float pressedRingScale = 0.32f;
        [SerializeField] int segments = 64;

        MaterialPropertyBlock block;
        Renderer ringRenderer;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            ringRenderer = ring.GetComponent<Renderer>();
            ring.sharedMesh = BuildRing(1f - ringWidth / ringRadius, 1f, segments);
        }

        public void Show(bool visible, Vector3 position, float depth, bool pressed)
        {
            if (gameObject.activeSelf != visible)
                gameObject.SetActive(visible);
            if (!visible)
                return;

            transform.position = position;
            ring.transform.localScale = Vector3.one * (ringRadius * Mathf.Lerp(1f, pressedRingScale, depth));

            var color = pressed ? ZutColors.Glow(ZutColors.Green, 4f)
                : ZutColors.Glow(Color.Lerp(ZutColors.Blue, ZutColors.Green, depth), 2.5f + depth);
            block.SetColor(BaseColor, color);
            dot.SetPropertyBlock(block);
            ringRenderer.SetPropertyBlock(block);
        }

        static Mesh BuildRing(float inner, float outer, int segments)
        {
            var vertices = new Vector3[segments * 2];
            var triangles = new int[segments * 12];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                var direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                vertices[i * 2] = direction * inner;
                vertices[i * 2 + 1] = direction * outer;

                int a = i * 2, b = a + 1, c = (a + 2) % vertices.Length, d = (a + 3) % vertices.Length;
                int k = i * 12;
                triangles[k] = a; triangles[k + 1] = c; triangles[k + 2] = b;
                triangles[k + 3] = b; triangles[k + 4] = c; triangles[k + 5] = d;
                triangles[k + 6] = a; triangles[k + 7] = b; triangles[k + 8] = c;
                triangles[k + 9] = b; triangles[k + 10] = d; triangles[k + 11] = c;
            }
            var mesh = new Mesh { name = "Cursor Ring", vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
