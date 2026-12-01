using IPZ.Tracking;
using UnityEngine;

namespace IPZ.Lobby
{
    /// Turns tracked hand landmarks into a screen pointer led by the index fingertip. Pushing the hand
    /// towards the camera presses: a RealSense depth stream measures the push in metres, and without it
    /// the hand growing in the image stands in for coming closer.
    [RequireComponent(typeof(HandTrackingReceiver))]
    public class HandPointer : MonoBehaviour
    {
        static readonly int[] HandPriority = { 1, 0, 3, 2 };
        const int Wrist = 0, IndexKnuckle = 5, IndexTip = 8, MiddleKnuckle = 9, PinkyKnuckle = 17;

        [SerializeField, Tooltip("Share of the camera frame on each side that maps past the screen edge, so edges are easy to reach.")]
        float edgeMargin = 0.15f;
        [SerializeField] float smoothing = 18f;
        [SerializeField, Tooltip("How much the pointer still follows the finger at full press, so the push does not drag it off a button.")]
        float pressedFollow = 0.2f;
        [SerializeField, Range(0f, 1f), Tooltip("Press depth from which the pointer starts to hold still.")]
        float steadyFrom = 0.35f;
        [SerializeField, Tooltip("Keeps the pointer alive through brief detection dropouts.")]
        float lostHandGraceSeconds = 0.2f;
        [SerializeField] float cameraAspect = 4f / 3f;

        [Header("Press depth")]
        [SerializeField, Tooltip("Push towards a depth camera, in metres, that takes a button all the way down.")]
        float pressTravelMetres = 0.08f;
        [SerializeField, Tooltip("Without depth data: the share of the hand's distance to push, judged by its size in the image.")]
        float pressTravelShare = 0.14f;
        [SerializeField] float depthSmoothing = 14f;
        [SerializeField, Tooltip("Seconds for the resting distance to settle when the hand stays closer.")]
        float restFollowSeconds = 2.5f;
        [SerializeField, Tooltip("Fingertip speed, in camera frames per second, at which the hand counts as aiming rather than pushing.")]
        float aimSpeed = 0.45f;
        [SerializeField, Tooltip("Seconds for the resting distance to follow the hand while it is aiming.")]
        float aimFollowSeconds = 0.12f;
        [SerializeField, Tooltip("Seconds for the resting distance to follow the hand moving away.")]
        float restRiseSeconds = 0.25f;
        [SerializeField, Tooltip("A depth reading that jumps further than this, in metres, is treated as a glitch until it persists.")]
        float depthJumpMetres = 0.25f;
        [SerializeField] float depthJumpSeconds = 0.3f;
        [SerializeField, Tooltip("Depth readings may drop out for a moment before falling back to the hand size.")]
        float depthDropoutSeconds = 0.5f;
        [SerializeField, Range(0f, 1f)] float pressAt = 0.97f;
        [SerializeField, Range(0f, 1f)] float releaseAt = 0.45f;

        readonly Vector3[] points = new Vector3[HandTrackingReceiver.LandmarkCount];
        HandTrackingReceiver receiver;
        float lastSeenAt = float.NegativeInfinity;
        float lastMetricAt = float.NegativeInfinity;
        float distance, rest, aimSpeedNow;
        Vector2 lastTip;
        float jumpSince = float.NegativeInfinity;
        bool hasPosition, hasDistance;
        int activeHand, distanceHand = -1;

        /// Pointer position, 0..1 on both axes, with the origin at the bottom left.
        public Vector2 Position { get; private set; }
        public bool IsVisible { get; private set; }
        public float PressDepth { get; private set; }
        public bool IsPressing { get; private set; }
        public bool UsesDepthCamera { get; private set; }
        public float DistanceMetres => UsesDepthCamera && hasDistance ? distance : 0f;
        public bool IsReceiving => receiver.IsReceiving;

        public bool IsHandPresent(int hand) => receiver.TryGetHand(hand, points);

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            // The tracker preview window usually has focus, and Unity would otherwise stop updating.
            Application.runInBackground = true;
        }

        void Update()
        {
            if (TryReadFirstHand())
            {
                lastSeenAt = Time.unscaledTime;
                UpdateAimSpeed();
                UpdateDepth();
                UpdatePosition();
                IsVisible = true;
            }
            else if (Time.unscaledTime - lastSeenAt > lostHandGraceSeconds)
            {
                IsVisible = false;
                hasPosition = false;
                ResetDepth();
            }
        }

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

        void UpdatePosition()
        {
            var tip = points[IndexTip];
            var target = new Vector2(Remap(tip.x), Remap(tip.y));
            float follow = Mathf.Lerp(1f, pressedFollow, Mathf.InverseLerp(steadyFrom, 1f, PressDepth));
            Position = hasPosition
                ? Vector2.Lerp(Position, target, (1f - Mathf.Exp(-smoothing * Time.unscaledDeltaTime)) * follow)
                : target;
            hasPosition = true;
        }

        void UpdateAimSpeed()
        {
            var tip = new Vector2(points[IndexTip].x, points[IndexTip].y);
            float dt = Time.unscaledDeltaTime;
            float speed = hasPosition && dt > 0f ? Vector2.Distance(tip, lastTip) / dt : 0f;
            aimSpeedNow = Mathf.Lerp(aimSpeedNow, speed, 1f - Mathf.Exp(-12f * dt));
            lastTip = tip;
        }

        void UpdateDepth()
        {
            float now = Time.unscaledTime;
            bool metric = receiver.TryGetDepth(activeHand, out float raw);
            if (metric)
                lastMetricAt = now;
            else if (UsesDepthCamera && hasDistance && now - lastMetricAt < depthDropoutSeconds)
                return;
            else
            {
                float size = HandSize();
                if (size < 1e-4f)
                    return;
                raw = 1f / size;
            }

            bool jumped = metric && hasDistance && UsesDepthCamera && Mathf.Abs(raw - distance) > depthJumpMetres;
            if (!jumped)
                jumpSince = float.NegativeInfinity;
            else if (float.IsNegativeInfinity(jumpSince))
                jumpSince = now;
            if (jumped && now - jumpSince < depthJumpSeconds)
                return;

            if (!hasDistance || jumped || metric != UsesDepthCamera || distanceHand != activeHand)
            {
                UsesDepthCamera = metric;
                distanceHand = activeHand;
                distance = rest = raw;
                hasDistance = true;
                PressDepth = 0f;
                IsPressing = false;
                return;
            }

            float dt = Time.unscaledDeltaTime;
            distance = Mathf.Lerp(distance, raw, 1f - Mathf.Exp(-depthSmoothing * dt));
            float aiming = Mathf.InverseLerp(aimSpeed * 0.5f, aimSpeed, aimSpeedNow);
            float settle = distance > rest ? restRiseSeconds : Mathf.Lerp(restFollowSeconds, aimFollowSeconds, aiming);
            rest = Mathf.Lerp(rest, distance, 1f - Mathf.Exp(-dt / settle));

            float travel = metric ? pressTravelMetres : pressTravelShare * rest;
            PressDepth = Mathf.Clamp01((rest - distance) / travel);
            IsPressing = PressDepth >= (IsPressing ? releaseAt : pressAt);
        }

        void ResetDepth()
        {
            hasDistance = false;
            distanceHand = -1;
            PressDepth = 0f;
            IsPressing = false;
        }

        float HandSize() => (Distance(points[Wrist], points[IndexKnuckle]) + Distance(points[Wrist], points[PinkyKnuckle])
                             + Distance(points[IndexKnuckle], points[PinkyKnuckle]) + Distance(points[Wrist], points[MiddleKnuckle])) * 0.25f;

        float Remap(float value) => Mathf.Clamp01((value - edgeMargin) / (1f - 2f * edgeMargin));

        // Landmarks are normalised per axis, so x is stretched back to the camera's proportions.
        float Distance(Vector3 a, Vector3 b) => new Vector2((a.x - b.x) * cameraAspect, a.y - b.y).magnitude;
    }
}
