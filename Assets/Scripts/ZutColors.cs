using UnityEngine;

namespace IPZ
{
    // Фірмова палітра ZUT (Західнопоморський технологічний університет) для всіх сцен і кнопок.
    // Гравець 1 завжди зелений, гравець 2 синій.
    public static class ZutColors
    {
        // Основні кольори з айдентики ZUT (пом'якшена, однорідна палітра).
        public static readonly Color Green = Hex(0x1E7E62);
        public static readonly Color Navy = Hex(0x16345E);
        public static readonly Color Blue = Hex(0x2D61A6);
        public static readonly Color Red = Hex(0xA64B55);
        public static readonly Color White = Hex(0xD8E2F0);

        // Додаткові темні відтінки для тла, панелей і приглушеного тексту.
        public static readonly Color Night = Hex(0x0A1324);
        public static readonly Color Deep = Hex(0x122342);
        public static readonly Color Muted = Hex(0x8EA2C0);

        // Колір гравця за номером (0 — перший, 1 — другий).
        public static Color Player(int player) => player == 0 ? Green : Blue;

        // Світліший варіант кольору, щоб текст краще читався на темному тлі.
        public static Color Light(Color color) => Color.Lerp(color, White, 0.34f);

        // HDR-колір для світіння: відтінок той самий, але найяскравіший канал підтягується до intensity
        // (у лінійному просторі). Значення понад 1 підхоплює ефект bloom, і об'єкт «світиться».
        public static Color Glow(Color color, float intensity)
        {
            var linear = color.linear;
            float peak = Mathf.Max(linear.r, Mathf.Max(linear.g, linear.b));
            if (peak <= 0f)
                return color;
            float scale = intensity / peak;
            var boosted = new Color(linear.r * scale, linear.g * scale, linear.b * scale).gamma;
            boosted.a = color.a;
            return boosted;
        }

        // Колір із шістнадцяткового запису 0xRRGGBB.
        static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
    }
}
