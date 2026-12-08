using IPZ.Tracking;
using UnityEngine;

namespace IPZ.Interaction
{
    // «Тицяння» пальцем: якщо кінчик вказівного пальця будь-якої руки потрапляє на кнопку PushButton,
    // кнопка підсвічується, а в момент першого дотику натискається.
    [RequireComponent(typeof(HandTrackingReceiver), typeof(HandDebugView), typeof(HandGrabber))]
    public class HandPoker : MonoBehaviour
    {
        // Номер точки кінчика вказівного пальця в моделі MediaPipe (21 точка на руку).
        const int IndexTip = 8;
        const int Hands = HandTrackingReceiver.HandCount;

        HandTrackingReceiver receiver;
        HandDebugView view;
        HandGrabber grabber;
        readonly Vector3[] points = new Vector3[HandTrackingReceiver.LandmarkCount];
        // Кнопка, якої кожна рука торкалася в попередньому кадрі: натискання спрацьовує лише на новий дотик.
        readonly PushButton[] touching = new PushButton[Hands];

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            view = GetComponent<HandDebugView>();
            grabber = GetComponent<HandGrabber>();
        }

        // Для кожної руки: якщо руки не видно або вона щось тримає щипком, тицяння вимикається.
        void Update()
        {
            for (int p = 0; p < Hands; p++)
            {
                if (!receiver.TryGetHand(p, points) || grabber.IsHolding(p))
                {
                    touching[p] = null;
                    continue;
                }

                // Переводимо кінчик пальця з координат кадру камери у світові координати сцени.
                var tip = view.ToWorld(points[IndexTip]);
                var button = FindTouched(tip);
                if (button != null)
                {
                    button.Hover();
                    if (touching[p] != button)
                        button.Press();
                }
                touching[p] = button;
            }
        }

        // Перша кнопка, в радіус якої (у площині XY) потрапляє кінчик пальця.
        static PushButton FindTouched(Vector3 tip)
        {
            foreach (var b in PushButton.All)
                if (Vector2.Distance(b.transform.position, tip) < b.Radius)
                    return b;
            return null;
        }
    }
}
