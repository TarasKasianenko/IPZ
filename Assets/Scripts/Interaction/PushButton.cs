using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace IPZ.Interaction
{
    // Фізична кнопка демо-сцени: кришка (cap) при натисканні швидко опускається, коротко тримається
    // внизу й плавно піднімається, а колір на мить спалахує білим. Після натискання є пауза (cooldown).
    public class PushButton : MonoBehaviour
    {
        // Усі активні кнопки; HandPoker перевіряє дотики саме до них.
        public static readonly List<PushButton> All = new List<PushButton>();

        [SerializeField] Transform cap;
        // Радіус «чутливої» зони навколо кнопки для дотику пальцем.
        [SerializeField] float radius = 1f;
        [SerializeField] float pressDepth = 0.15f;
        [SerializeField] float pressScale = 0.9f;
        // Тривалість фаз анімації: опускання, утримання внизу, підйом (секунди).
        [SerializeField] float downTime = 0.06f;
        [SerializeField] float holdTime = 0.08f;
        [SerializeField] float upTime = 0.3f;
        // Мінімальний час між двома натисканнями, щоб один дотик не спрацював кілька разів.
        [SerializeField] float cooldown = 0.4f;
        [SerializeField, Range(0f, 1f)] float flash = 0.6f;
        [SerializeField, Range(0f, 1f)] float hoverHighlight = 0.2f;

        // Що робити при натисканні: налаштовується в інспекторі або з коду.
        public UnityEvent onPressed = new UnityEvent();

        Renderer capRenderer;
        Color capColor;
        Vector3 capRest;
        Vector3 capScale;
        float pressedAt = float.NegativeInfinity;
        int hoverFrame = -1;

        public float Radius => radius;

        // Запам'ятовуємо положення, масштаб і колір кришки в спокої.
        void Awake()
        {
            if (cap == null)
                return;
            capRest = cap.localPosition;
            capScale = cap.localScale;
            capRenderer = cap.GetComponent<Renderer>();
            if (capRenderer != null)
                capColor = capRenderer.material.color;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        public void Hover() => hoverFrame = Time.frameCount;

        public void SetCapColor(Color color) => capColor = color;

        // Натискання: повертає false, якщо кнопку натиснули зовсім нещодавно.
        public bool Press()
        {
            if (Time.time - pressedAt < cooldown)
                return false;
            pressedAt = Time.time;
            onPressed.Invoke();
            return true;
        }

        // Анімація залежить лише від часу з моменту натискання:
        // depth росте 0→1 під час опускання, тримається 1, потім спадає до 0 під час підйому.
        void Update()
        {
            if (cap == null)
                return;

            float since = Time.time - pressedAt;
            float depth = since < downTime
                ? since / downTime
                : 1f - Mathf.Clamp01((since - downTime - holdTime) / upTime);
            depth = Mathf.SmoothStep(0f, 1f, depth);

            // Кришка опускається й трохи «сплющується» в ширину.
            cap.localPosition = capRest - Vector3.up * (pressDepth * depth);
            var squash = Mathf.Lerp(1f, pressScale, depth);
            cap.localScale = new Vector3(capScale.x * squash, capScale.y, capScale.z * squash);

            if (capRenderer != null)
            {
                float highlight = Mathf.Max(flash * depth, hoverFrame >= Time.frameCount - 1 ? hoverHighlight : 0f);
                capRenderer.material.color = Color.Lerp(capColor, Color.white, highlight);
            }
        }
    }
}
