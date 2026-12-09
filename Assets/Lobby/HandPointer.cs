using IPZ.Tracking;
using UnityEngine;

namespace IPZ.Lobby
{
    /// Turns tracked hand landmarks into a screen pointer: the point between the thumb and
    /// index fingertips moves it, and pinching those fingers together acts as a press.
    [RequireComponent(typeof(HandTrackingReceiver))]
    public class HandPointer : MonoBehaviour
    {
        // У якому порядку шукати руку для вказівника: спершу руки гравця 1, потім гравця 2.
        static readonly int[] HandPriority = { 1, 0, 3, 2 };
        // Номери точок MediaPipe: зап'ястя, кінчик великого, кінчик вказівного, основа середнього пальця.
        const int Wrist = 0, ThumbTip = 4, IndexTip = 8, MiddleKnuckle = 9;

        [SerializeField, Tooltip("Share of the camera frame on each side that maps past the screen edge, so edges are easy to reach.")]
        float edgeMargin = 0.15f;
        // Згладжування руху курсора (більше — швидше реагує, менше — плавніше, але з запізненням).
        [SerializeField] float smoothing = 18f;
        // Пороги щипка відносно розміру долоні: натиснути нижче першого, відпустити вище другого (гістерезис).
        [SerializeField] float pinchPressRatio = 0.28f;
        [SerializeField] float pinchReleaseRatio = 0.42f;
        [SerializeField, Tooltip("Keeps the pointer alive through brief detection dropouts.")]
        float lostHandGraceSeconds = 0.2f;
        // Пропорції кадру камери трекера, щоб відстані по x і y були порівнянними.
        [SerializeField] float cameraAspect = 4f / 3f;

        readonly Vector3[] points = new Vector3[HandTrackingReceiver.LandmarkCount];
        HandTrackingReceiver receiver;
        float lastSeenAt = float.NegativeInfinity;
        bool hasPosition;
        // Рука, яка зараз керує курсором; поки її видно, інші руки не перехоплюють керування.
        int activeHand;

        /// Pointer position, 0..1 on both axes, with the origin at the bottom left.
        public Vector2 Position { get; private set; }
        public bool IsVisible { get; private set; }
        public bool IsPressing { get; private set; }
        public bool IsReceiving => receiver.IsReceiving;

        public bool IsHandPresent(int hand) => receiver.TryGetHand(hand, points);

        // Відстань до руки в метрах з камери глибини (RealSense); false — глибини немає.
        public bool TryGetDepth(int hand, out float metres) => receiver.TryGetDepth(hand, out metres);

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            // The tracker preview window usually has focus, and Unity would otherwise stop updating.
            Application.runInBackground = true;
        }

        // Є рука — оновлюємо позицію й щипок; руку загублено надовго — курсор зникає.
        void Update()
        {
            if (TryReadFirstHand())
            {
                lastSeenAt = Time.unscaledTime;
                UpdatePosition();
                UpdatePinch();
                IsVisible = true;
            }
            else if (Time.unscaledTime - lastSeenAt > lostHandGraceSeconds)
            {
                IsVisible = false;
                IsPressing = false;
                hasPosition = false;
            }
        }

        // Спершу тримаємося поточної руки, інакше беремо першу видиму за пріоритетом.
        bool TryReadFirstHand()
        {
            if (IsVisible && receiver.TryGetHand(activeHand, points))
                return true;
            foreach (int hand in HandPriority)
            {
                if (receiver.TryGetHand(hand, points))
                {
                    activeHand = hand;
                    return true;
                }
            }
            return false;
        }

        // Курсор — точка між великим і вказівним пальцями, розтягнута від країв кадру й згладжена.
        void UpdatePosition()
        {
            var between = (points[ThumbTip] + points[IndexTip]) * 0.5f;
            var target = new Vector2(Remap(between.x), Remap(between.y));
            Position = hasPosition
                ? Vector2.Lerp(Position, target, 1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime))
                : target;
            hasPosition = true;
        }

        // Щипок = великий і вказівний близько відносно розміру долоні (тож не залежить від відстані до камери).
        void UpdatePinch()
        {
            float handSize = Distance(points[Wrist], points[MiddleKnuckle]);
            if (handSize < 1e-4f)
                return;

            float ratio = Distance(points[ThumbTip], points[IndexTip]) / handSize;
            IsPressing = ratio < (IsPressing ? pinchReleaseRatio : pinchPressRatio);
        }

        // Краї кадру (edgeMargin) відображаються за межі екрана, щоб до кнопок біля країв легко дотягтися.
        float Remap(float value) => Mathf.Clamp01((value - edgeMargin) / (1f - 2f * edgeMargin));

        // Landmarks are normalised per axis, so x is stretched back to the camera's proportions.
        float Distance(Vector3 a, Vector3 b) => new Vector2((a.x - b.x) * cameraAspect, a.y - b.y).magnitude;
    }
}
