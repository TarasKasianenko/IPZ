using UnityEngine;

namespace IPZ.Guide
{
    /// Малюнки для карток інструкції: долоня, значки й картки для кожної гри.
    /// Усе в координатах картки (x від -1.4 до 1.4, y від -1 до 1): зліва жест, посередині стрілка, справа результат.
    public static class GuideArt
    {
        static readonly Color White = ZutColors.Glow(ZutColors.White, 1.3f);
        static readonly Color Green = ZutColors.Glow(ZutColors.Green, 2f);
        static readonly Color Blue = ZutColors.Glow(ZutColors.Blue, 2f);
        static readonly Color Red = ZutColors.Glow(ZutColors.Red, 1.8f);
        static readonly Color Gold = ZutColors.Glow(new Color(1f, 0.78f, 0.22f), 1.6f);
        static readonly Color Dim = Color.Lerp(ZutColors.Deep, ZutColors.Blue, 0.45f);
        static readonly Color FrameColor = ZutColors.Glow(ZutColors.Blue, 1.2f);

        const float Thin = 0.035f;
        const float Bold = 0.06f;
        static readonly Vector2 Gesture = new Vector2(-0.72f, -0.05f);
        static readonly Vector2 Result = new Vector2(0.78f, -0.05f);

        static float Smooth(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));
        static float Wave(float t) => Mathf.Sin(t * Mathf.PI * 2f);

        // ---------- Основа картки ----------

        /// Рамка картки й стрілка «жест → результат».
        public static void Frame(Sketch s)
        {
            float w = Sketch.HalfWidth - 0.03f, h = Sketch.HalfHeight - 0.03f;
            s.Pen(FrameColor, 0.03f);
            s.Point(new Vector2(-w, -h));
            s.Point(new Vector2(w, -h));
            s.Point(new Vector2(w, h));
            s.Point(new Vector2(-w, h));
            s.Stroke(true);
            s.Arrow(Dim, Thin, new Vector2(-0.12f, -0.05f), new Vector2(0.16f, -0.05f));
        }

        // ---------- Долоня ----------

        /// Долоня спереду. curl: 0 — розкрита, 1 — кулак; pinch: великий і вказівний пальці зводяться;
        /// thumbUp: великий палець угору (з кулаком — «клас»).
        public static void Hand(Sketch s, Vector2 c, float size, float curl, float pinch, float thumbUp, Color color)
        {
            Vector2 P(float x, float y) => c + new Vector2(x, y) * size;
            float w = Bold * size * 1.6f;
            s.Circle(color, w, P(0f, 0f), 0.42f * size);

            var pinchPoint = new Vector2(-0.48f, 0.62f);
            var bases = new[] { new Vector2(-0.26f, 0.36f), new Vector2(-0.08f, 0.41f), new Vector2(0.1f, 0.39f), new Vector2(0.27f, 0.31f) };
            var lengths = new[] { 0.56f, 0.62f, 0.56f, 0.44f };
            for (int i = 0; i < 4; i++)
            {
                var b = bases[i];
                var tip = b + new Vector2(0f, lengths[i] * (1f - 0.8f * curl));
                if (i == 0 && pinch > 0f)
                {
                    // Вказівний згинається назустріч великому.
                    tip = Vector2.Lerp(tip, pinchPoint + new Vector2(0.03f, 0.04f), pinch);
                    var mid = Vector2.Lerp(b, tip, 0.5f) + new Vector2(0.06f, 0.1f) * pinch;
                    s.Line(color, w, P(b.x, b.y), P(mid.x, mid.y), P(tip.x, tip.y));
                    continue;
                }
                s.Line(color, w, P(b.x, b.y), P(tip.x, tip.y));
            }

            var thumbBase = new Vector2(-0.36f, -0.1f);
            var thumbTip = new Vector2(-0.8f, 0.28f);
            thumbTip = Vector2.Lerp(thumbTip, new Vector2(-0.1f, 0.05f), curl * (1f - thumbUp));
            thumbTip = Vector2.Lerp(thumbTip, new Vector2(-0.42f, 0.8f), thumbUp);
            thumbTip = Vector2.Lerp(thumbTip, pinchPoint, pinch);
            var thumbMid = Vector2.Lerp(thumbBase, thumbTip, 0.5f) + new Vector2(-0.1f, 0f) * (1f - curl);
            s.Line(color, w, P(thumbBase.x, thumbBase.y), P(thumbMid.x, thumbMid.y), P(thumbTip.x, thumbTip.y));
        }

        // ---------- Значки ----------

        /// Кільце утримання: заповнюється, поки жест тримається.
        static void HoldRing(Sketch s, Vector2 centre, float radius, float progress, Color color)
        {
            s.Circle(Dim, Thin, centre, radius);
            if (progress > 0.01f)
                s.Arc(color, Bold, centre, radius, 90f, 90f - 360f * Mathf.Clamp01(progress));
        }

        static void Check(Sketch s, Vector2 c, float k, Color color)
        {
            s.Pen(color, Bold * 1.3f);
            s.Point(c + new Vector2(-0.24f, 0.02f) * k);
            s.Point(c + new Vector2(-0.06f, -0.17f) * k);
            s.Point(c + new Vector2(0.26f, 0.22f) * k);
            s.Stroke();
        }

        static void PauseBars(Sketch s, Vector2 c, Color color)
        {
            s.Line(color, 0.11f, c + new Vector2(-0.1f, -0.2f), c + new Vector2(-0.1f, 0.2f));
            s.Line(color, 0.11f, c + new Vector2(0.1f, -0.2f), c + new Vector2(0.1f, 0.2f));
        }

        static void Play(Sketch s, Vector2 c, Color color)
        {
            s.Pen(color, Bold);
            s.Point(c + new Vector2(-0.14f, -0.22f));
            s.Point(c + new Vector2(0.22f, 0f));
            s.Point(c + new Vector2(-0.14f, 0.22f));
            s.Stroke(true);
        }

        static void House(Sketch s, Vector2 c, Color color)
        {
            s.Pen(color, Bold);
            s.Point(c + new Vector2(-0.24f, -0.25f));
            s.Point(c + new Vector2(-0.24f, 0.05f));
            s.Point(c + new Vector2(0f, 0.28f));
            s.Point(c + new Vector2(0.24f, 0.05f));
            s.Point(c + new Vector2(0.24f, -0.25f));
            s.Stroke(true);
            s.Line(color, Thin, c + new Vector2(-0.06f, -0.25f), c + new Vector2(-0.06f, -0.08f), c + new Vector2(0.06f, -0.08f));
            s.Line(color, Thin, c + new Vector2(0.06f, -0.08f), c + new Vector2(0.06f, -0.25f));
        }

        /// Маленька камера: показує, де «до камери», а де «до себе».
        static void CameraIcon(Sketch s, Vector2 c)
        {
            s.Pen(Dim, Thin);
            s.Point(c + new Vector2(-0.14f, -0.09f));
            s.Point(c + new Vector2(0.14f, -0.09f));
            s.Point(c + new Vector2(0.14f, 0.09f));
            s.Point(c + new Vector2(-0.14f, 0.09f));
            s.Stroke(true);
            s.Circle(Dim, Thin, c, 0.05f);
        }

        /// Результат, який з'являється після утримання жесту: спершу блідий, потім яскравий.
        static Color Reveal(float t, float at, Color color) => t >= at ? color : Dim;

        // ---------- Спільні картки жестів руками ----------

        /// Відкрита долоня → гравець готовий.
        public static void Ready(Sketch s, float t)
        {
            float progress = Smooth(0f, 0.55f, t);
            Hand(s, Gesture + new Vector2(0.04f * Wave(t * 2f), 0f), 0.62f, 0f, 0f, 0f, White);
            HoldRing(s, Gesture, 0.78f, progress, Green);
            Check(s, Result, 1.4f, Reveal(t, 0.55f, Green));
        }

        /// Кулак (тримати) → пауза.
        public static void Pause(Sketch s, float t)
        {
            Hand(s, Gesture, 0.62f, 1f, 0f, 0f, White);
            HoldRing(s, Gesture, 0.78f, Smooth(0f, 0.55f, t), White);
            if (t >= 0.55f)
                PauseBars(s, Result, White);
            else
                Play(s, Result, Dim);
        }

        /// Великий палець угору → продовжити / ще раз.
        public static void Resume(Sketch s, float t)
        {
            Hand(s, Gesture, 0.62f, 1f, 0f, 1f, White);
            HoldRing(s, Gesture, 0.78f, Smooth(0f, 0.55f, t), Green);
            Play(s, Result, Reveal(t, 0.55f, Green));
        }

        /// Кулак довго → меню.
        public static void Menu(Sketch s, float t)
        {
            Hand(s, Gesture, 0.62f, 1f, 0f, 0f, White);
            HoldRing(s, Gesture, 0.78f, Smooth(0f, 0.8f, t), Red);
            House(s, Result, Reveal(t, 0.8f, Red));
        }

        // ---------- Air Hockey ----------

        static void Table(Sketch s, Vector2 c)
        {
            s.Pen(Dim, Thin);
            s.Point(c + new Vector2(-0.5f, -0.62f));
            s.Point(c + new Vector2(0.5f, -0.62f));
            s.Point(c + new Vector2(0.5f, 0.62f));
            s.Point(c + new Vector2(-0.5f, 0.62f));
            s.Stroke(true);
            s.Line(Dim, Thin, c + new Vector2(-0.5f, 0f), c + new Vector2(0.5f, 0f));
        }

        /// Рух долоні → битка рухається так само.
        public static void HockeyMove(Sketch s, float t)
        {
            var offset = new Vector2(Mathf.Cos(t * Mathf.PI * 2f), Mathf.Sin(t * Mathf.PI * 2f)) * 0.2f;
            Hand(s, Gesture + offset, 0.55f, 0f, 0f, 0f, White);
            Table(s, Result);
            s.Circle(White, Thin, Result + new Vector2(0.18f, 0.35f), 0.07f);
            var mallet = Result + new Vector2(offset.x * 1.4f, -0.32f + offset.y * 0.9f);
            s.Circle(Green, Bold, mallet, 0.14f);
            s.Circle(Green, Thin, mallet, 0.06f);
        }

        /// Долоня до камери → битка вперед (атака), до себе → назад.
        public static void HockeyDepth(Sketch s, float t)
        {
            float k = Wave(t);
            CameraIcon(s, new Vector2(-0.72f, 0.82f));
            Hand(s, Gesture + new Vector2(0f, -0.08f), 0.5f + 0.16f * k, 0f, 0f, 0f, White);
            s.Arrow(Dim, Thin, Gesture + new Vector2(0.5f, -0.4f), Gesture + new Vector2(0.5f, 0.55f));
            Table(s, Result);
            var mallet = Result + new Vector2(0f, -0.3f + 0.22f * k);
            s.Circle(Green, Bold, mallet, 0.14f);
            s.Circle(Green, Thin, mallet, 0.06f);
        }

        // ---------- Labirynt ----------

        static void Board(Sketch s, Vector2 c, Vector2 ball)
        {
            s.Pen(Dim, Thin);
            s.Point(c + new Vector2(-0.52f, -0.52f));
            s.Point(c + new Vector2(0.52f, -0.52f));
            s.Point(c + new Vector2(0.52f, 0.52f));
            s.Point(c + new Vector2(-0.52f, 0.52f));
            s.Stroke(true);
            s.Circle(White, Bold, c + ball, 0.1f);
        }

        /// Гравець 1 (зелений): долоня вгору-вниз → дошка нахиляється, кулька котиться вгору-вниз.
        public static void TiltVertical(Sketch s, float t)
        {
            float k = Wave(t);
            Hand(s, Gesture + new Vector2(0f, 0.22f * k), 0.5f, 0f, 0f, 0f, Green);
            Board(s, Result, new Vector2(0f, 0.36f * Wave(t - 0.08f)));
            s.Line(Green, Bold, Result + new Vector2(0.66f, -0.45f), Result + new Vector2(0.66f, 0.45f));
        }

        /// Гравець 2 (синій): долоня вліво-вправо → кулька котиться вліво-вправо.
        public static void TiltHorizontal(Sketch s, float t)
        {
            float k = Wave(t);
            Hand(s, Gesture + new Vector2(0.2f * k, 0f), 0.5f, 0f, 0f, 0f, Blue);
            Board(s, Result, new Vector2(0.36f * Wave(t - 0.08f), 0f));
            s.Line(Blue, Bold, Result + new Vector2(-0.45f, -0.66f), Result + new Vector2(0.45f, -0.66f));
        }

        // ---------- Proca ----------

        /// Рогатка з кулькою в кишені; pull — наскільки відтягнута гумка (кишеня йде вліво-вниз).
        static void SlingshotIcon(Sketch s, Vector2 c, float pull, bool loaded, Color ballColor)
        {
            var left = c + new Vector2(-0.12f, 0.35f);
            var right = c + new Vector2(0.14f, 0.35f);
            s.Line(White, Bold, c + new Vector2(0f, -0.55f), c + new Vector2(0f, 0f));
            s.Line(White, Bold, left, c, right);
            var pouch = c + new Vector2(0f, 0.3f) + new Vector2(-0.42f, -0.3f) * pull;
            s.Line(Gold, Thin, left, pouch, right);
            if (loaded)
                s.Circle(ballColor, Bold, pouch, 0.09f);
        }

        /// Звести великий і вказівний пальці → узяти снаряд.
        public static void SlingPinch(Sketch s, float t)
        {
            float pinch = Smooth(0.1f, 0.5f, t);
            Hand(s, Gesture, 0.6f, 0f, pinch, 0f, White);
            SlingshotIcon(s, Result + new Vector2(-0.05f, 0f), 0f, true, pinch >= 0.99f ? Gold : White);
        }

        /// Тримаючи пальці зведеними, відвести руку до себе → гумка натягується.
        public static void SlingPull(Sketch s, float t)
        {
            float pull = Smooth(0.1f, 0.7f, t);
            CameraIcon(s, new Vector2(-0.72f, 0.82f));
            Hand(s, Gesture + new Vector2(0f, -0.15f * pull), 0.6f - 0.18f * pull, 0f, 1f, 0f, White);
            s.Arrow(Dim, Thin, Gesture + new Vector2(0.48f, 0.45f), Gesture + new Vector2(0.48f, -0.45f));
            SlingshotIcon(s, Result + new Vector2(0.1f, 0f), pull, true, Gold);
        }

        /// Розвести пальці → постріл, снаряд летить дугою.
        public static void SlingRelease(Sketch s, float t)
        {
            float open = Smooth(0.25f, 0.35f, t);
            Hand(s, Gesture + new Vector2(0f, -0.15f), 0.42f, 0f, 1f - open, 0f, White);
            var sling = Result + new Vector2(-0.35f, 0f);
            SlingshotIcon(s, sling, 1f - open, t < 0.3f, Gold);
            var target = Result + new Vector2(0.45f, -0.4f);
            s.Circle(Red, Bold, target, 0.1f);
            if (t >= 0.3f)
            {
                float f = Smooth(0.3f, 0.85f, t);
                var start = sling + new Vector2(0f, 0.3f);
                var p = Vector2.Lerp(start, target, f) + new Vector2(0f, 0.55f * Mathf.Sin(f * Mathf.PI));
                s.Circle(Gold, Bold, p, 0.08f);
            }
        }

        // ---------- Набори карток для кожної гри ----------

        public static readonly ControlsGuide.CardArt[] AirHockey = { Ready, HockeyMove, HockeyDepth, Pause, Resume };
        public static readonly ControlsGuide.CardArt[] Maze = { Ready, TiltVertical, TiltHorizontal, Pause, Resume };
        public static readonly ControlsGuide.CardArt[] Slingshot = { Ready, SlingPinch, SlingPull, SlingRelease, Pause, Resume };
    }
}
