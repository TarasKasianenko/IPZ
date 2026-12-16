using IPZ.Tracking;
using UnityEngine;

namespace IPZ.Runner
{
    /// Керування всім тілом для гри «Bieg» за позою MediaPipe Pose (33 точки).
    /// Після калібрування (гравець стоїть рівно й нерухомо) порівнює тіло з вихідним положенням:
    /// крок убік — інша доріжка, підскок — стрибок, присідання — перекид, обидві руки над головою — пауза.
    /// Усі відстані вимірюються в довжинах тулуба (плечі–стегна), тож не залежать від того, як далеко людина від камери.
    public class BodyControl
    {
        // Номери точок у моделі MediaPipe Pose.
        const int Nose = 0, LeftShoulder = 11, RightShoulder = 12, LeftWrist = 15, RightWrist = 16, LeftHip = 23, RightHip = 24;

        // Кадр камери 4:3, а координати нормовані до 0..1 по кожній осі; x розтягуємо до справжніх пропорцій.
        const float CameraAspect = 4f / 3f;
        // Точка вважається видимою, якщо модель упевнена в ній більше за це.
        const float MinVisibility = 0.5f;
        // Тіло, якого не видно довше, вважається відсутнім (короткі пропадання ігноруються).
        const float LostGraceSeconds = 0.35f;
        // Згладжування точок між кадрами (більше — швидше реагує, але більше тремтить).
        const float Smoothing = 0.55f;

        // Доріжка змінюється, коли центр тіла зсунувся від середини більше ніж на LaneEnter тулуба,
        // і повертається до середини, коли зсув менший за LaneExit (гістерезис проти тремтіння на межі).
        const float LaneEnter = 0.55f;
        const float LaneExit = 0.35f;
        // Стрибок: плечі піднялися вище вихідного рівня на JumpRise тулуба; знову можна стрибнути, коли опустилися нижче JumpRearm.
        const float JumpRise = 0.17f;
        const float JumpRearm = 0.08f;
        // Перекид: плечі опустилися на CrouchDrop тулуба; знову можна, коли піднялися вище CrouchRearm.
        const float CrouchDrop = 0.3f;
        const float CrouchRearm = 0.15f;
        // Калібрування: стояти рівно й нерухомо стільки секунд (рух плечей менший за StillMotion тулуба за секунду).
        const float CalibrationSeconds = 1.2f;
        const float StillMotion = 0.35f;
        // Поки гравець стоїть рівно, вихідна висота плечей і довжина тулуба повільно підлаштовуються
        // (людина могла підійти ближче чи відійти).
        const float BaselineAdapt = 1.5f;

        readonly Vector4[] raw = new Vector4[HandTrackingReceiver.PoseLandmarkCount];
        readonly Vector2[] points = new Vector2[HandTrackingReceiver.PoseLandmarkCount];
        bool hasPoints;
        float lastSeenAt = float.NegativeInfinity;
        float lastAnalysedAt = float.NaN;

        float baseShoulderY, baseTorso, centreX;
        float stillSince = float.NaN;
        Vector2 lastShoulders;
        bool jumpArmed = true, crouchArmed = true;
        bool jumpPressed, rollPressed;
        float bothHandsSince = float.NaN, oneHandSince = float.NaN;

        /// Чи видно людину (плечі й стегна) у кадрі.
        public bool IsPresent { get; private set; }
        /// Чи вже відкалібровано вихідне положення (середина й висота плечей).
        public bool IsCalibrated { get; private set; }
        /// Наскільки завершене калібрування, 0..1 (для індикатора «стій рівно»).
        public float CalibrationProgress { get; private set; }
        /// Доріжка, на якій стоїть гравець: -1 — ліва, 0 — середня, 1 — права.
        public int Lane { get; private set; }
        /// Зсув тіла від середини в довжинах тулуба (для індикатора на екрані).
        public float Offset { get; private set; }
        /// Підйом плечей відносно вихідного рівня в довжинах тулуба: більше нуля — вище, менше — нижче.
        public float Rise { get; private set; }
        /// Скільки секунд обидві руки тримаються над головою (0 — не тримаються).
        public float BothHandsUpSeconds { get; private set; }
        /// Скільки секунд лише одна рука тримається над головою.
        public float OneHandUpSeconds { get; private set; }

        /// Стрибок, який ще не забрала гра: повертає true один раз на кожен підскок.
        public bool TakeJump()
        {
            bool value = jumpPressed;
            jumpPressed = false;
            return value;
        }

        /// Присідання (перекид), яке ще не забрала гра.
        public bool TakeRoll()
        {
            bool value = rollPressed;
            rollPressed = false;
            return value;
        }

        /// Скинути калібрування (наприклад, новий гравець стає перед камерою).
        public void Recalibrate()
        {
            IsCalibrated = false;
            CalibrationProgress = 0f;
            stillSince = float.NaN;
            Lane = 0;
        }

        /// Забути накопичені жести, щоб рух, зроблений до початку гри, не спрацював одразу.
        public void ClearGestures()
        {
            jumpPressed = rollPressed = false;
            bothHandsSince = oneHandSince = float.NaN;
            BothHandsUpSeconds = OneHandUpSeconds = 0f;
        }

        public void Update(HandTrackingReceiver receiver, float now)
        {
            if (receiver.TryGetPose(raw) && Visible(LeftShoulder) && Visible(RightShoulder) && Visible(LeftHip) && Visible(RightHip))
            {
                for (int i = 0; i < raw.Length; i++)
                {
                    var p = new Vector2(raw[i].x * CameraAspect, raw[i].y);
                    points[i] = hasPoints ? Vector2.Lerp(points[i], p, Smoothing) : p;
                }
                hasPoints = true;
                lastSeenAt = now;
                IsPresent = true;
                Analyse(now);
            }
            else if (now - lastSeenAt > LostGraceSeconds)
            {
                IsPresent = false;
                hasPoints = false;
                lastAnalysedAt = float.NaN;
                stillSince = float.NaN;
                CalibrationProgress = 0f;
                bothHandsSince = oneHandSince = float.NaN;
                BothHandsUpSeconds = OneHandUpSeconds = 0f;
            }
        }

        bool Visible(int index) => raw[index].w >= MinVisibility;

        void Analyse(float now)
        {
            var shoulders = (points[LeftShoulder] + points[RightShoulder]) * 0.5f;
            var hips = (points[LeftHip] + points[RightHip]) * 0.5f;
            float torso = Mathf.Max(0.02f, Vector2.Distance(shoulders, hips));
            float bodyX = (shoulders.x + hips.x) * 0.5f;

            // Нерухомість: плечі майже не рухаються (для калібрування).
            float dt = float.IsNaN(lastAnalysedAt) ? 1f : Mathf.Max(1e-3f, now - lastAnalysedAt);
            lastAnalysedAt = now;
            float motion = Vector2.Distance(shoulders, lastShoulders) / torso / dt;
            lastShoulders = shoulders;

            if (!IsCalibrated)
            {
                if (motion > StillMotion || float.IsNaN(stillSince))
                    stillSince = now;
                CalibrationProgress = Mathf.Clamp01((now - stillSince) / CalibrationSeconds);
                if (CalibrationProgress >= 1f)
                {
                    IsCalibrated = true;
                    baseShoulderY = shoulders.y;
                    baseTorso = torso;
                    centreX = bodyX;
                    Lane = 0;
                    jumpArmed = crouchArmed = true;
                    ClearGestures();
                }
                return;
            }

            // Доріжка — за зсувом центру тіла від точки калібрування.
            Offset = (bodyX - centreX) / baseTorso;
            int lane = Lane;
            if (Offset > LaneEnter)
                lane = 1;
            else if (Offset < -LaneEnter)
                lane = -1;
            else if (Mathf.Abs(Offset) < LaneExit)
                lane = 0;
            Lane = lane;

            // Стрибок і перекид — за висотою плечей відносно вихідної.
            Rise = (shoulders.y - baseShoulderY) / baseTorso;
            if (jumpArmed && Rise > JumpRise)
            {
                jumpPressed = true;
                jumpArmed = false;
            }
            else if (Rise < JumpRearm)
            {
                jumpArmed = true;
            }
            if (crouchArmed && Rise < -CrouchDrop)
            {
                rollPressed = true;
                crouchArmed = false;
            }
            else if (Rise > -CrouchRearm)
            {
                crouchArmed = true;
            }

            // Стоїть рівно — вихідний рівень повільно підтягується (людина підійшла ближче чи відійшла).
            if (Mathf.Abs(Rise) < JumpRearm && motion < StillMotion)
            {
                float k = 1f - Mathf.Exp(-BaselineAdapt * dt);
                baseShoulderY = Mathf.Lerp(baseShoulderY, shoulders.y, k);
                baseTorso = Mathf.Lerp(baseTorso, torso, k);
            }

            // Руки над головою: зап'ястя вище за ніс на чверть тулуба.
            float headY = points[Nose].y + torso * 0.25f;
            bool left = raw[LeftWrist].w >= MinVisibility && points[LeftWrist].y > headY;
            bool right = raw[RightWrist].w >= MinVisibility && points[RightWrist].y > headY;
            BothHandsUpSeconds = Hold(left && right, ref bothHandsSince, now);
            OneHandUpSeconds = Hold(left != right, ref oneHandSince, now);
        }

        static float Hold(bool active, ref float since, float now)
        {
            if (!active)
            {
                since = float.NaN;
                return 0f;
            }
            if (float.IsNaN(since))
                since = now;
            return now - since;
        }
    }
}
