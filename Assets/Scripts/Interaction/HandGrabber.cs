using IPZ.Tracking;
using UnityEngine;

namespace IPZ.Interaction
{
    // Захоплення об'єктів щипком: зведи великий і вказівний пальці біля об'єкта Grabbable — він
    // прилипає до точки між пальцями й рухається (і обертається) разом із рукою, доки пальці зведені.
    [RequireComponent(typeof(HandTrackingReceiver), typeof(HandDebugView))]
    public class HandGrabber : MonoBehaviour
    {
        // Номери точок руки MediaPipe: зап'ястя, кінчик великого, кінчик вказівного, основа середнього пальця.
        const int Wrist = 0;
        const int ThumbTip = 4;
        const int IndexTip = 8;
        const int MiddleBase = 9;
        const int Hands = HandTrackingReceiver.HandCount;

        // Пороги щипка (відстань між пальцями / розмір долоні): почати захват нижче pinchStart, відпустити вище pinchEnd.
        [SerializeField] float pinchStart = 0.35f;
        [SerializeField] float pinchEnd = 0.5f;
        // Як далеко від точки щипка може бути об'єкт, щоб його можна було взяти.
        [SerializeField] float grabRadius = 1.5f;
        // Наскільки швидко об'єкт доганяє руку (більше — жорсткіше, менше — плавніше).
        [SerializeField] float followSharpness = 20f;
        [SerializeField] bool rotateWithHand = true;

        HandTrackingReceiver receiver;
        HandDebugView view;
        readonly Vector3[] points = new Vector3[HandTrackingReceiver.LandmarkCount];
        // Стан кожної руки: чи щипок, що тримає, зсув об'єкта від точки щипка, початковий кут руки й поворот об'єкта.
        readonly bool[] pinching = new bool[Hands];
        readonly Grabbable[] held = new Grabbable[Hands];
        readonly Vector3[] offsets = new Vector3[Hands];
        readonly float[] startAngles = new float[Hands];
        readonly Quaternion[] startRotations = new Quaternion[Hands];

        public bool IsHolding(int hand) => held[hand] != null;

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            view = GetComponent<HandDebugView>();
        }

        // Для кожної з чотирьох рук: оновлюємо щипок, рухаємо взятий об'єкт або шукаємо новий поруч.
        void Update()
        {
            for (int p = 0; p < Hands; p++)
            {
                if (!receiver.TryGetHand(p, points))
                {
                    pinching[p] = false;
                    Drop(p);
                    continue;
                }

                // Розмір долоні (зап'ястя → основа середнього пальця) робить щипок незалежним від відстані до камери.
                float size = Vector2.Distance(points[Wrist], points[MiddleBase]);
                float pinch = size > 1e-4f ? Vector2.Distance(points[ThumbTip], points[IndexTip]) / size : 1f;
                // Гістерезис: різні пороги для початку й кінця щипка прибирають «тремтіння» на межі.
                pinching[p] = pinching[p] ? pinch < pinchEnd : pinch < pinchStart;
                Vector3 cursor = view.ToWorld((points[ThumbTip] + points[IndexTip]) * 0.5f);
                float angle = HandAngle();

                if (held[p] != null)
                {
                    if (!pinching[p])
                    {
                        Drop(p);
                        continue;
                    }
                    Follow(p, cursor, angle);
                    continue;
                }

                var nearest = FindNearest(cursor);
                if (nearest == null)
                    continue;
                nearest.Hover();
                // Щипок біля об'єкта: беремо його, запам'ятавши зсув і кути, щоб він не «стрибнув» у центр руки.
                if (pinching[p])
                {
                    held[p] = nearest;
                    offsets[p] = nearest.transform.position - cursor;
                    startAngles[p] = angle;
                    startRotations[p] = nearest.transform.rotation;
                    nearest.Grab(p);
                }
            }
        }

        // Плавно ведемо об'єкт за рукою (z лишається тим самим) і повертаємо на той кут, на який повернулася кисть.
        void Follow(int p, Vector3 cursor, float angle)
        {
            var t = held[p].transform;
            float k = 1f - Mathf.Exp(-followSharpness * Time.deltaTime);

            var target = cursor + offsets[p];
            target.z = t.position.z;
            t.position = Vector3.Lerp(t.position, target, k);

            if (rotateWithHand)
            {
                float delta = Mathf.DeltaAngle(startAngles[p], angle);
                var targetRotation = Quaternion.AngleAxis(delta, Vector3.forward) * startRotations[p];
                t.rotation = Quaternion.Slerp(t.rotation, targetRotation, k);
            }
        }

        // Кут кисті в площині екрана: напрямок від зап'ястя до основи середнього пальця.
        float HandAngle()
        {
            Vector3 dir = view.ToWorld(points[MiddleBase]) - view.ToWorld(points[Wrist]);
            return Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        }

        // При вимкненні компонента всі об'єкти відпускаються.
        void OnDisable()
        {
            for (int p = 0; p < Hands; p++)
                Drop(p);
        }

        void Drop(int hand)
        {
            if (held[hand] == null)
                return;
            held[hand].Release();
            held[hand] = null;
        }

        // Найближчий вільний об'єкт у межах grabRadius від точки щипка.
        Grabbable FindNearest(Vector3 cursor)
        {
            Grabbable best = null;
            float bestDist = grabRadius;
            foreach (var g in Grabbable.All)
            {
                if (g.IsHeld)
                    continue;
                float d = Vector2.Distance(g.transform.position, cursor);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = g;
                }
            }
            return best;
        }
    }
}
