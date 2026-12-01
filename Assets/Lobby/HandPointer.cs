using System.Collections.Generic;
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
        [SerializeField, Tooltip("A push is measured from the farthest point the hand reached within this many seconds.")]
        float pushWindowSeconds = 0.9f;
        [SerializeField, Tooltip("A push that has not gone all the way down after this many seconds is dropped as drift.")]
        float pushTimeoutSeconds = 1.5f;
        [SerializeField, Range(0f, 1f), Tooltip("Press depth from which the start of the push is held fixed.")]
        float engageAt = 0.3f;
        [SerializeField, Tooltip("Sideways movement, as a share of the hand's distance, always allowed during a push.")]
        float sidewaysAllowance = 0.04f;
        [SerializeField, Tooltip("Extra sideways movement allowed per unit of forward push; anything more counts as aiming.")]
        float sidewaysPerPush = 0.6f;
        [SerializeField, Tooltip("Width and height of the camera view at one metre, in metres.")]
        Vector2 viewAtOneMetre = new Vector2(1.37f, 0.77f);
        [SerializeField, Tooltip("A depth reading that jumps further than this, in metres, is treated as a glitch until it persists.")]
        float depthJumpMetres = 0.25f;
        [SerializeField] float depthJumpSeconds = 0.3f;
        [SerializeField, Tooltip("Depth readings may drop out for a moment before falling back to the hand size.")]
        float depthDropoutSeconds = 0.5f;
        [SerializeField, Range(0f, 1f)] float pressAt = 0.97f;
        [SerializeField, Range(0f, 1f)] float releaseAt = 0.45f;

        struct Sample
        {
            public float Time, Distance;
            public Vector2 Tip;
        }

        readonly Vector3[] points = new Vector3[HandTrackingReceiver.LandmarkCount];
        readonly List<Sample> history = new List<Sample>();
        readonly float[] recent = new float[5];
        readonly float[] sorted = new float[5];
        HandTrackingReceiver receiver;
        float lastSeenAt = float.NegativeInfinity;
        float lastMetricAt = float.NegativeInfinity;
        float distance;
        float jumpSince = float.NegativeInfinity;
        bool hasPosition, hasDistance, engaged;
        int activeHand, distanceHand = -1, recentCount;
        long lastPacket = -1;
        Sample anchor;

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
                long packet = receiver.PacketTime;
                if (packet != lastPacket)
                {
                    lastPacket = packet;
                    UpdateDepth();
                }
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

            if (!hasDistance || metric != UsesDepthCamera || distanceHand != activeHand)
                recentCount = 0;
            raw = Median(raw);
            bool jumped = metric && hasDistance && UsesDepthCamera && Mathf.Abs(raw - distance) > depthJumpMetres;
            if (!jumped)
                jumpSince = float.NegativeInfinity;
            else if (float.IsNegativeInfinity(jumpSince))
                jumpSince = now;
            if (jumped && now - jumpSince < depthJumpSeconds)
                return;

            var sample = new Sample { Time = now, Distance = raw, Tip = new Vector2(points[IndexTip].x, points[IndexTip].y) };
            if (!hasDistance || jumped || metric != UsesDepthCamera || distanceHand != activeHand)
            {
                UsesDepthCamera = metric;
                distanceHand = activeHand;
                hasDistance = true;
                distance = raw;
                StartOver(sample);
                return;
            }

            distance = Mathf.Lerp(distance, raw, 0.5f);
            sample.Distance = distance;
            history.Add(sample);
            if (!engaged)
                FindAnchor(now);

            float push = (anchor.Distance - distance) / anchor.Distance;
            var moved = sample.Tip - anchor.Tip;
            float sideways = new Vector2(moved.x * viewAtOneMetre.x, moved.y * viewAtOneMetre.y).magnitude;
            float travel = metric ? pressTravelMetres / anchor.Distance : pressTravelShare;

            bool aiming = sideways > sidewaysAllowance + sidewaysPerPush * Mathf.Max(0f, push);
            bool drifting = engaged && !IsPressing && now - anchor.Time > pushTimeoutSeconds;
            if (aiming || drifting)
            {
                StartOver(sample);
                return;
            }

            PressDepth = Mathf.Clamp01(push / travel);
            IsPressing = PressDepth >= (IsPressing ? releaseAt : pressAt);
            if (!engaged && PressDepth >= engageAt)
                engaged = true;
            else if (engaged && !IsPressing && PressDepth < engageAt * 0.3f)
                engaged = false;
        }

        void FindAnchor(float now)
        {
            int stale = 0;
            while (stale < history.Count - 1 && now - history[stale].Time > pushWindowSeconds)
                stale++;
            if (stale > 0)
                history.RemoveRange(0, stale);
            anchor = history[0];
            foreach (var h in history)
                if (h.Distance > anchor.Distance)
                    anchor = h;
        }

        void StartOver(Sample sample)
        {
            history.Clear();
            history.Add(sample);
            anchor = sample;
            engaged = false;
            PressDepth = 0f;
            IsPressing = false;
        }

        float Median(float value)
        {
            if (recentCount < recent.Length)
                recentCount++;
            for (int i = recent.Length - 1; i > 0; i--)
                recent[i] = recent[i - 1];
            recent[0] = value;
            System.Array.Copy(recent, sorted, recentCount);
            System.Array.Sort(sorted, 0, recentCount);
            return sorted[recentCount / 2];
        }

        void ResetDepth()
        {
            hasDistance = false;
            distanceHand = -1;
            recentCount = 0;
            history.Clear();
            engaged = false;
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
