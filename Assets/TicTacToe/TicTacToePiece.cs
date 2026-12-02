using UnityEngine;

namespace IPZ.TicTacToe
{
    public class TicTacToePiece : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] int mark;
        [SerializeField] Transform body;
        [SerializeField] Transform shadow;
        [SerializeField] Renderer halo;
        [SerializeField] float liftScale = 0.16f;
        [SerializeField] float liftHeight = 0.9f;
        [SerializeField] Vector2 restShadow = new Vector2(0.07f, -0.09f);
        [SerializeField] Vector2 liftedShadow = new Vector2(0.5f, -0.65f);
        [SerializeField] float sharpness = 14f;

        Material haloMaterial;
        Color haloColor;
        Vector3 target;
        float targetLift, lift, targetGlow, glow, shadowZ;
        bool initialised;

        public int Mark => mark;
        public Vector3 Home { get; private set; }
        public int Cell { get; set; } = -1;
        public bool IsSettled => ((Vector2)transform.localPosition - (Vector2)target).sqrMagnitude < 0.0025f;

        void Awake() => Initialise();

        void Initialise()
        {
            if (initialised)
                return;
            initialised = true;
            haloMaterial = halo.material;
            haloColor = haloMaterial.GetColor(BaseColor);
            shadowZ = shadow.localPosition.z;
            Home = transform.localPosition;
            target = Home;
            Apply();
        }

        void OnDestroy()
        {
            if (haloMaterial != null)
                Destroy(haloMaterial);
        }

        public void MoveTo(Vector2 position, bool lifted)
        {
            Initialise();
            target = new Vector3(position.x, position.y, Home.z);
            targetLift = lifted ? 1f : 0f;
        }

        public void ReturnHome()
        {
            Cell = -1;
            MoveTo(Home, false);
        }

        public void Glow(float amount) => targetGlow = amount;

        void Update()
        {
            float k = 1f - Mathf.Exp(-sharpness * Time.unscaledDeltaTime);
            var position = Vector3.Lerp(transform.localPosition, target, k);
            lift = Mathf.Lerp(lift, targetLift, k);
            glow = Mathf.Lerp(glow, targetGlow, k);
            position.z = target.z - liftHeight * lift;
            transform.localPosition = position;
            Apply();
        }

        void Apply()
        {
            body.localScale = Vector3.one * (1f + liftScale * lift);
            var offset = Vector2.Lerp(restShadow, liftedShadow, lift);
            shadow.localPosition = new Vector3(offset.x, offset.y, shadowZ + liftHeight * lift);
            shadow.localScale = Vector3.one * (1f + liftScale * 0.5f * lift);
            var colour = haloColor * glow;
            colour.a = 1f;
            haloMaterial.SetColor(BaseColor, colour);
            halo.enabled = glow > 0.01f;
        }
    }
}
