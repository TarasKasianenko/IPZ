using UnityEngine;

namespace IPZ.Interaction
{
    // Кнопка «змінити колір» для демо-сцени взаємодії: кожне натискання фарбує вибраний
    // (останній узятий рукою) об'єкт у наступний колір палітри, а сама кнопка показує колір, який буде далі.
    [RequireComponent(typeof(PushButton))]
    public class ColorCycler : MonoBehaviour
    {
        // Об'єкт, який фарбується, якщо рукою ще нічого не брали.
        [SerializeField] Grabbable defaultTarget;
        // Кольори, що перебираються по колу.
        [SerializeField] Color[] palette =
        {
            new Color(0.95f, 0.3f, 0.25f),
            new Color(0.25f, 0.6f, 0.95f),
            new Color(0.3f, 0.85f, 0.4f),
            new Color(0.95f, 0.8f, 0.2f),
            new Color(0.7f, 0.35f, 0.9f),
        };

        PushButton button;
        // Індекс кольору, який буде застосовано наступним натисканням.
        int next;

        // На старті кришка кнопки показує перший колір палітри.
        void Start()
        {
            button = GetComponent<PushButton>();
            button.SetCapColor(palette[next]);
        }

        // Викликається подією onPressed кнопки: фарбує ціль і зсуває індекс по колу.
        public void Next()
        {
            var target = Grabbable.Selected != null ? Grabbable.Selected : defaultTarget;
            if (target == null || palette.Length == 0)
                return;
            target.SetBaseColor(palette[next]);
            next = (next + 1) % palette.Length;
            button.SetCapColor(palette[next]);
        }
    }
}
