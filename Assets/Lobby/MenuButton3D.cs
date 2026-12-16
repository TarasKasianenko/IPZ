using UnityEngine;

namespace IPZ.Lobby
{
    /// Дії кнопок меню. Нові значення додаються лише в кінець: сцена зберігає дію як номер у цьому списку.
    public enum MenuAction
    {
        Play, Players, HowToPlay, HandCheck, Sound, Fullscreen, About, Quit, Back,
        Cameras, CameraP1Prev, CameraP1Next, CameraP2Prev, CameraP2Next, CameraScan, PlayMaze,
        PlaySlingshot, PlayRunner,
    }

    /// Об'ємна кнопка меню одного кольору із заокругленими краями.
    /// Складається з темнішої «основи» знизу, кольорового верху, світлішої вставки на верху (імітує фаску)
    /// і темного напису в тон кнопки. Під курсором кнопка світлішає й трохи збільшується,
    /// а при натисканні верх опускається на основу, як справжня клавіша.
    public class MenuButton3D : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] MenuAction action;
        [Tooltip("Рухома частина (верх кнопки з написом), що опускається при натисканні.")]
        [SerializeField] Transform visual;
        [SerializeField] Renderer face;
        [SerializeField] Renderer inner;
        [SerializeField] Renderer bottom;
        [SerializeField] TextMesh label;
        [Tooltip("Додаткові написи на кнопці (наприклад «GRA 1»), що фарбуються так само, як головний.")]
        [SerializeField] TextMesh[] extraTexts;
        [Tooltip("Основний колір кнопки; всі відтінки (верх, основа, напис) рахуються з нього.")]
        [SerializeField] Color color = ZutColors.Blue;
        [Tooltip("Наскільки верх кнопки піднятий над основою (у світлових одиницях).")]
        [SerializeField] float lift = 0.16f;
        [SerializeField] float hoverScale = 1.04f;
        [SerializeField] float animationSpeed = 18f;

        MaterialPropertyBlock faceBlock, innerBlock, bottomBlock;
        Color faceColor, innerColor, bottomColor, textColor;
        // Плавні значення анімації: 0..1 для підсвітки й натискання.
        float hoverAmount, pressAmount;
        bool hovered, pressed;
        Vector3 restPosition, baseScale;

        public MenuAction Action => action;
        public string Text { set => label.text = value; }

        void Awake()
        {
            faceBlock = new MaterialPropertyBlock();
            innerBlock = new MaterialPropertyBlock();
            bottomBlock = new MaterialPropertyBlock();
            restPosition = visual.localPosition;
            baseScale = transform.localScale;

            // Усі відтінки тримаються в спокійній, однорідній гамі ZUT без різкого контрасту.
            faceColor = Color.Lerp(color, ZutColors.Deep, 0.25f);
            innerColor = Color.Lerp(color, ZutColors.White, 0.14f);
            bottomColor = Color.Lerp(color, ZutColors.Night, 0.55f);
            textColor = ZutColors.White;

            label.color = textColor;
            if (extraTexts != null)
                foreach (var text in extraTexts)
                    text.color = textColor;
            Apply();
        }

        /// Меню щокадру повідомляє, чи кнопка під курсором і чи натиснута.
        public void SetState(bool isHovered, bool isPressed)
        {
            hovered = isHovered;
            pressed = isPressed;
        }

        void Update()
        {
            // Експоненційне згладжування не залежить від частоти кадрів.
            float t = 1f - Mathf.Exp(-animationSpeed * Time.unscaledDeltaTime);
            hoverAmount = Mathf.Lerp(hoverAmount, hovered || pressed ? 1f : 0f, t);
            pressAmount = Mathf.Lerp(pressAmount, pressed ? 1f : 0f, t);
            Apply();
        }

        void Apply()
        {
            // Натиснутий верх опускається вниз на висоту «підйому» і трохи вглиб, закриваючи основу.
            visual.localPosition = restPosition + new Vector3(0f, -lift * 0.85f, lift * 0.5f) * pressAmount;
            transform.localScale = baseScale * Mathf.Lerp(1f, hoverScale, hoverAmount * (1f - pressAmount));

            float glow = hoverAmount * 0.12f;
            faceBlock.SetColor(BaseColor, Color.Lerp(faceColor, ZutColors.White, glow));
            innerBlock.SetColor(BaseColor, Color.Lerp(innerColor, ZutColors.White, glow * 1.2f));
            bottomBlock.SetColor(BaseColor, bottomColor);
            face.SetPropertyBlock(faceBlock);
            inner.SetPropertyBlock(innerBlock);
            bottom.SetPropertyBlock(bottomBlock);
        }
    }
}
