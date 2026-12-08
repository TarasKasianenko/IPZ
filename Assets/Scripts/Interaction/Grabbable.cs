using System.Collections.Generic;
using UnityEngine;

namespace IPZ.Interaction
{
    // Об'єкт, який можна взяти щипком (HandGrabber). Підсвічується, коли рука поруч,
    // і сильніше, коли його тримають. Поки об'єкт у руці, фізика для нього вимикається (kinematic).
    public class Grabbable : MonoBehaviour
    {
        // Усі активні об'єкти, що можна взяти: HandGrabber шукає серед них найближчий.
        public static readonly List<Grabbable> All = new List<Grabbable>();
        // Останній взятий об'єкт (його, наприклад, фарбує ColorCycler).
        public static Grabbable Selected { get; private set; }

        [SerializeField, Range(0f, 1f)] float hoverHighlight = 0.3f;
        [SerializeField, Range(0f, 1f)] float heldHighlight = 0.55f;

        Renderer rend;
        Color baseColor;
        Rigidbody body;
        bool wasKinematic;
        // Кадр, у якому рука востаннє була поруч (для підсвітки).
        int hoverFrame = -1;

        // Номер руки, що тримає об'єкт, або -1, якщо його ніхто не тримає.
        public int HeldBy { get; private set; } = -1;
        public bool IsHeld => HeldBy >= 0;
        public Color BaseColor => baseColor;

        void Awake()
        {
            rend = GetComponent<Renderer>();
            if (rend != null)
                baseColor = rend.material.color;
            body = GetComponent<Rigidbody>();
        }

        // Реєстрація в загальному списку на час, поки об'єкт активний.
        void OnEnable() => All.Add(this);

        void OnDisable()
        {
            All.Remove(this);
            if (Selected == this)
                Selected = null;
        }

        // Рука поруч у цьому кадрі.
        public void Hover() => hoverFrame = Time.frameCount;

        public void SetBaseColor(Color color) => baseColor = color;

        // Рука взяла об'єкт: запам'ятовуємо, чи був він kinematic, і вимикаємо фізику, щоб він ішов за рукою.
        public void Grab(int hand)
        {
            HeldBy = hand;
            Selected = this;
            if (body != null)
            {
                wasKinematic = body.isKinematic;
                body.isKinematic = true;
            }
        }

        // Рука відпустила: повертаємо попередній режим фізики.
        public void Release()
        {
            HeldBy = -1;
            if (body != null)
                body.isKinematic = wasKinematic;
        }

        // Колір = базовий, змішаний з білим: сильніше, якщо тримають, слабше, якщо рука поруч (цей або минулий кадр).
        void LateUpdate()
        {
            if (rend == null)
                return;
            float highlight = IsHeld ? heldHighlight : hoverFrame >= Time.frameCount - 1 ? hoverHighlight : 0f;
            rend.material.color = Color.Lerp(baseColor, Color.white, highlight);
        }
    }
}
