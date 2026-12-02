using UnityEngine;

namespace IPZ.Lobby
{
    public enum MenuAction
    {
        Play, Players, HowToPlay, HandCheck, Sound, Fullscreen, About, Quit, Back,
        Cameras, CameraP1Prev, CameraP1Next, CameraP2Prev, CameraP2Next, CameraScan, PlayMaze, PlayRandom, PlayTicTacToe, PlaySlingshot, PlayShooter,
    }

    /// A glossy pill button standing on its own coloured base: the face sinks onto the base as deep as
    /// the hand pushes, its glow dims as it goes down, and it fires when it bottoms out.
    public class MenuButton3D : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] MenuAction action;
        [SerializeField] Transform face;
        [SerializeField] Renderer faceRenderer;
        [SerializeField] Renderer haloRenderer;
        [SerializeField] Color accent = ZutColors.Blue;
        [SerializeField] TextMesh label;
        [SerializeField] TextMesh labelShadow;
        [SerializeField] float travel = 0.3f;
        [SerializeField] float lift = 0.1f;
        [SerializeField] float hoverBrightness = 1.35f;
        [SerializeField] float pressedBrightness = 0.8f;
        [SerializeField] float haloIdle = 0.55f;
        [SerializeField] float haloHover = 1.6f;
        [SerializeField] Transform depthFill;
        [SerializeField] float depthFillWidth = 1f;
        [SerializeField] float animationSpeed = 22f;
        [SerializeField] float flashSeconds = 0.35f;

        Material faceMaterial, haloMaterial, fillMaterial;
        float labelSize;
        Renderer fillRenderer;
        float currentDepth, currentHover, targetDepth, flash;
        bool hovered, pressed;

        public MenuAction Action => action;

        public string Label => label.text;

        public float LabelScale
        {
            set
            {
                label.characterSize = labelSize * value;
                if (labelShadow != null)
                    labelShadow.characterSize = labelSize * value;
            }
        }

        public string Text
        {
            set
            {
                label.text = value.ToUpperInvariant();
                if (labelShadow != null)
                    labelShadow.text = label.text;
            }
        }

        void Awake()
        {
            if (depthFill != null)
            {
                fillRenderer = depthFill.GetComponent<Renderer>();
                fillMaterial = fillRenderer.material;
            }
            labelSize = label.characterSize;
            faceMaterial = faceRenderer.material;
            haloMaterial = haloRenderer.material;
            ApplyLook(0f, 0f, 0f);
            Place(0f);
        }

        void OnDestroy()
        {
            if (faceMaterial != null)
                Destroy(faceMaterial);
            if (haloMaterial != null)
                Destroy(haloMaterial);
            if (fillMaterial != null)
                Destroy(fillMaterial);
        }

        void OnDisable()
        {
            hovered = pressed = false;
            targetDepth = currentDepth = currentHover = flash = 0f;
            if (face != null)
                Place(0f);
        }

        public void SetState(bool isHovered, float depth, bool isPressed)
        {
            hovered = isHovered;
            targetDepth = isHovered ? Mathf.Clamp01(depth) : 0f;
            pressed = isHovered && isPressed;
        }

        public void Flash() => flash = 1f;

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float t = 1f - Mathf.Exp(-animationSpeed * dt);
            currentDepth = Mathf.Lerp(currentDepth, pressed ? 1f : targetDepth, t);
            currentHover = Mathf.Lerp(currentHover, hovered ? 1f : 0f, t);
            flash = Mathf.MoveTowards(flash, 0f, dt / flashSeconds);

            Place(currentDepth);
            ApplyLook(currentDepth, currentHover, flash);
            UpdateFill();
        }

        void Place(float depth)
        {
            face.localPosition = new Vector3(0f, lift * (1f - depth), -0.01f - travel * (1f - depth));
        }

        void ApplyLook(float depth, float hover, float flashAmount)
        {
            float brightness = Mathf.Lerp(1f, hoverBrightness, hover) * Mathf.Lerp(1f, pressedBrightness, depth) + flashAmount * 0.8f;
            faceMaterial.SetColor(BaseColor, new Color(brightness, brightness, brightness, 1f));

            float halo = Mathf.Lerp(haloIdle, haloHover, hover) * Mathf.Lerp(1f, 0.35f, depth) + flashAmount * 2.5f;
            var glow = accent * halo;
            glow.a = 1f;
            haloMaterial.SetColor(BaseColor, glow);
        }

        void UpdateFill()
        {
            if (depthFill == null)
                return;
            bool visible = currentDepth > 0.01f;
            if (fillRenderer.enabled != visible)
                fillRenderer.enabled = visible;
            if (!visible)
                return;

            float width = depthFillWidth * currentDepth;
            depthFill.localScale = new Vector3(width, depthFill.localScale.y, 1f);
            var position = depthFill.localPosition;
            depthFill.localPosition = new Vector3((width - depthFillWidth) * 0.5f, position.y, position.z);
            var fillColor = Color.Lerp(Color.Lerp(accent, Color.white, 0.3f), Color.white, currentDepth >= 0.99f ? 0.6f : 0f);
            fillMaterial.SetColor(BaseColor, ZutColors.Glow(fillColor, 2f + 2.5f * currentDepth));
        }
    }
}
