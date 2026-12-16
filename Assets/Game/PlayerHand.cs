using IPZ.Tracking;
using UnityEngine;

namespace IPZ.AirHockey
{
    // Жести, які розпізнають ігри: відкрита долоня, кулак і великий палець угору.
    public enum HandGesture { None, OpenPalm, Fist, ThumbUp }

    /// One player's hand: palm position plus a gesture that must stay stable before it counts.
    public class PlayerHand
    {
        // Номери потрібних точок руки в моделі MediaPipe.
        const int Wrist = 0, ThumbIp = 3, ThumbTip = 4, IndexKnuckle = 5, IndexTip = 8, MiddleKnuckle = 9, PinkyKnuckle = 17;
        // Кінчики й середні суглоби чотирьох пальців (без великого) та точки, з яких рахується центр долоні.
        static readonly int[] FingerTips = { 8, 12, 16, 20 };
        static readonly int[] FingerMiddles = { 6, 10, 14, 18 };
        static readonly int[] PalmPoints = { Wrist, IndexKnuckle, MiddleKnuckle, 13, PinkyKnuckle };

        const float CameraAspect = 4f / 3f;
        // Короткі пропадання руки (до 0.2 с) ігноруються; жест має триматися 0.15 с, щоб вважатися зміненим.
        const float LostGraceSeconds = 0.2f;
        const float GestureFlickerSeconds = 0.15f;
        // Пороги щипка (відстань між кінчиками великого й вказівного пальців у 3D, поділена на розмір долоні).
        // Відпускання має вищий поріг, ніж натискання, щоб щипок не «тремтів» на межі.
        const float PinchPressRatio = 0.35f;
        const float PinchReleaseRatio = 0.55f;
        // Розведені пальці мають протриматися стільки, щоб щипок вважався відпущеним (один кадр-збій трекера не стріляє).
        const float PinchReleaseSeconds = 0.08f;
        // Згладжування відношення щипка між кадрами (0..1, більше — швидше реагує).
        const float PinchSmoothing = 0.6f;
        // Біля краю кадру MediaPipe домальовує обрізані пальці навмання, тож там щипок не відпускається.
        const float PinchEdgeMargin = 0.04f;

        readonly Vector3[] points = new Vector3[HandTrackingReceiver.LandmarkCount];
        // Слоти трекера (номери рук 0–3), з яких цей гравець бере руку.
        readonly int[] slots;
        int lastSlot = -1;
        float lastSeenAt = float.NegativeInfinity;
        // Жест, що бачимо зараз, і коли він з'явився; стабільний жест і скільки він тримається.
        HandGesture candidate;
        float candidateSince;
        float stableSince;
        float heldSeconds;
        bool consumed;
        float pinchRatio = float.NaN;
        float pinchOpenSince = float.NaN;

        public bool IsPresent { get; private set; }
        public Vector2 Palm { get; private set; }
        public HandGesture Gesture { get; private set; }
        // Чи зведені зараз великий і вказівний пальці (щипок), наприклад щоб натягнути рогатку.
        public bool IsPinching { get; private set; }
        // Точка посередині між кінчиками великого й вказівного пальців, у координатах кадру 0..1.
        public Vector2 PinchPoint { get; private set; }
        // Чи дає камера глибину для цієї руки (RealSense) і згладжена відстань від камери до руки в метрах.
        public bool HasDepth { get; private set; }
        public float Depth { get; private set; }

        /// Slots are tracker hand indexes, so a single player can use a hand from either side of the frame.
        public PlayerHand(params int[] slots) => this.slots = slots;

        // Щокадру: шукаємо руку (спершу ту саму, що минулого разу), рахуємо долоню, щипок і жест,
        // а потім «стабілізуємо» жест, щоб миготіння розпізнавання не давало хибних команд.
        public void Update(HandTrackingReceiver receiver, float now)
        {
            var seen = HandGesture.None;
            bool found = lastSlot >= 0 && receiver.TryGetHand(lastSlot, points);
            foreach (int slot in slots)
            {
                if (found)
                    break;
                if (!receiver.TryGetHand(slot, points))
                    continue;
                found = true;
                lastSlot = slot;
            }

            if (found)
            {
                lastSeenAt = now;
                IsPresent = true;
                Palm = ReadPalm();
                PinchPoint = (points[ThumbTip] + points[IndexTip]) * 0.5f;
                IsPinching = ReadPinch(now);
                seen = Classify();
                ReadDepth(receiver);
            }
            else if (now - lastSeenAt > LostGraceSeconds)
            {
                IsPresent = false;
                IsPinching = false;
                HasDepth = false;
                pinchRatio = float.NaN;
                pinchOpenSince = float.NaN;
            }

            if (seen != candidate)
            {
                candidate = seen;
                candidateSince = now;
            }
            if (candidate != Gesture && now - candidateSince >= GestureFlickerSeconds)
            {
                Gesture = candidate;
                stableSince = candidateSince;
                consumed = false;
            }

            heldSeconds = now - stableSince;
        }

        // Жест тримається щонайменше seconds і ще не був «використаний» як команда.
        public bool IsHolding(HandGesture gesture, float seconds) =>
            IsPresent && Gesture == gesture && heldSeconds >= seconds && (!consumed || gesture == HandGesture.OpenPalm);

        // Те саме, але без урахування «використання» (для довгого утримання, наприклад виходу в меню).
        public bool HasHeld(HandGesture gesture, float seconds) =>
            IsPresent && Gesture == gesture && heldSeconds >= seconds;

        /// One-shot commands stop counting until the hand changes gesture, so one fist cannot fire twice.
        /// An open palm is a state rather than a command, so it keeps counting.
        public void Consume() => consumed = true;

        // Центр долоні — середнє зап'ястя й основ пальців (стабільніше за кінчики пальців).
        Vector2 ReadPalm()
        {
            var sum = Vector2.zero;
            foreach (int i in PalmPoints)
                sum += (Vector2)points[i];
            return sum / PalmPoints.Length;
        }

        // Відстань до руки з камери глибини, згладжена від тремтіння вимірювань (кілька мм між кадрами).
        // Короткий пропуск глибини не скидає її: зберігається останнє значення, поки рука в кадрі.
        void ReadDepth(HandTrackingReceiver receiver)
        {
            if (!receiver.TryGetDepth(lastSlot, out float metres))
                return;
            Depth = HasDepth ? Mathf.Lerp(Depth, metres, DepthSmoothing) : metres;
            HasDepth = true;
        }

        const float DepthSmoothing = 0.35f;

        // Щипок із гістерезисом: щоб почати, пальці треба звести ближче, ніж потім розвести для відпускання.
        // Відстані рахуються в 3D (MediaPipe дає й глибину точок), тож поворот кисті чи рука, відведена
        // до себе, не «розводять» пальці на картинці. Розмір долоні — найбільший із кількох відрізків,
        // щоб нахил долоні до камери не роздував відношення.
        bool ReadPinch(float now)
        {
            float handSize = Mathf.Max(Distance3(Wrist, MiddleKnuckle), Distance3(IndexKnuckle, PinkyKnuckle) * 1.25f,
                Distance3(Wrist, IndexKnuckle));
            if (handSize < 1e-4f)
                return IsPinching;
            float ratio = Distance3(ThumbTip, IndexTip) / handSize;
            pinchRatio = float.IsNaN(pinchRatio) ? ratio : Mathf.Lerp(pinchRatio, ratio, PinchSmoothing);

            if (!IsPinching)
            {
                pinchOpenSince = float.NaN;
                return pinchRatio < PinchPressRatio;
            }
            if (pinchRatio < PinchReleaseRatio || NearEdge(ThumbTip) || NearEdge(IndexTip))
            {
                pinchOpenSince = float.NaN;
                return true;
            }
            if (float.IsNaN(pinchOpenSince))
                pinchOpenSince = now;
            return now - pinchOpenSince < PinchReleaseSeconds;
        }

        bool NearEdge(int i) =>
            points[i].x < PinchEdgeMargin || points[i].x > 1f - PinchEdgeMargin ||
            points[i].y < PinchEdgeMargin || points[i].y > 1f - PinchEdgeMargin;

        // Палець вважається випрямленим, якщо кінчик далі від зап'ястя, ніж середній суглоб.
        // Усі чотири випрямлені — долоня; жоден — кулак або «великий палець угору», якщо великий відставлений і стирчить вгору.
        HandGesture Classify()
        {
            int extended = 0;
            for (int i = 0; i < FingerTips.Length; i++)
                if (Distance(FingerTips[i], Wrist) > Distance(FingerMiddles[i], Wrist) * 1.05f)
                    extended++;

            if (extended == FingerTips.Length)
                return HandGesture.OpenPalm;
            if (extended > 0)
                return HandGesture.None;

            float handSize = Distance(Wrist, MiddleKnuckle);
            bool thumbOut = Distance(ThumbTip, PinkyKnuckle) > Distance(ThumbIp, PinkyKnuckle) * 1.02f;
            bool thumbAbove = points[ThumbTip].y > points[IndexKnuckle].y + handSize * 0.4f;
            return thumbOut && thumbAbove ? HandGesture.ThumbUp : HandGesture.Fist;
        }

        // Landmarks are normalised per axis, so x is stretched back to the camera's proportions.
        float Distance(int a, int b) =>
            new Vector2((points[a].x - points[b].x) * CameraAspect, points[a].y - points[b].y).magnitude;

        // z у MediaPipe має той самий масштаб, що й x (ширина кадру).
        float Distance3(int a, int b) =>
            new Vector3((points[a].x - points[b].x) * CameraAspect, points[a].y - points[b].y,
                (points[a].z - points[b].z) * CameraAspect).magnitude;
    }
}
