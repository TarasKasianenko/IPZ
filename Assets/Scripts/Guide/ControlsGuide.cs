using System.Collections.Generic;
using UnityEngine;

namespace IPZ.Guide
{
    /// Візуальна інструкція без тексту: ряд анімованих карток під панеллю повідомлень гри.
    /// Кожна картка — коротка петля: зліва жест (долоня або фігурка), посередині стрілка, справа — що станеться в грі.
    /// Гра показує інструкцію, поки чекає гравців або стоїть на паузі (SetVisible).
    public class ControlsGuide : MonoBehaviour
    {
        /// Малює картку в момент t (0..1, петля повторюється).
        public delegate void CardArt(Sketch sketch, float t);

        // Скільки секунд триває одна петля анімації картки.
        const float Period = 2.6f;
        // Ряд карток трохи ширший за панель повідомлень; між картками і від панелі — невеликі проміжки.
        const float RowWidthToPanel = 1.2f;
        const float CardFill = 0.9f;

        readonly List<(Sketch sketch, CardArt art)> cards = new List<(Sketch, CardArt)>();
        bool visible = true;

        /// Створює ряд карток одразу під панеллю повідомлень (у тому ж батьківському об'єкті й шарі, що й панель).
        public static ControlsGuide Attach(GameObject messagePanel, params CardArt[] arts)
        {
            var panel = messagePanel.transform;
            var go = new GameObject("Controls Guide");
            go.layer = messagePanel.layer;
            go.transform.SetParent(panel.parent, false);
            var guide = go.AddComponent<ControlsGuide>();

            var size = panel.localScale;
            float cardWidth = size.x * RowWidthToPanel / arts.Length;
            float scale = cardWidth * CardFill / (Sketch.HalfWidth * 2f);
            float cardHeight = Sketch.HalfHeight * 2f * scale;
            var pos = panel.localPosition;
            float y = pos.y - size.y * 0.5f - size.y * 0.06f - cardHeight * 0.5f;
            // Ближче до камери за панель (у всіх іграх камера дивиться в бік +z).
            go.transform.localPosition = new Vector3(pos.x, y, pos.z - 0.15f);
            go.transform.localRotation = panel.localRotation;

            var background = Sketch.MaterialFor(ZutColors.Deep);
            for (int i = 0; i < arts.Length; i++)
            {
                var card = new GameObject($"Card {i + 1}").transform;
                card.gameObject.layer = go.layer;
                card.SetParent(go.transform, false);
                card.localPosition = new Vector3((i - (arts.Length - 1) * 0.5f) * cardWidth, 0f, 0f);
                card.localScale = Vector3.one * scale;

                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(quad.GetComponent<Collider>());
                quad.name = "Background";
                quad.layer = go.layer;
                quad.transform.SetParent(card, false);
                quad.transform.localScale = new Vector3(Sketch.HalfWidth * 2f, Sketch.HalfHeight * 2f, 1f);
                var renderer = quad.GetComponent<Renderer>();
                renderer.sharedMaterial = background;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                guide.cards.Add((new Sketch(card), arts[i]));
            }
            return guide;
        }

        public void SetVisible(bool show)
        {
            if (visible == show)
                return;
            visible = show;
            gameObject.SetActive(show);
        }

        void Update()
        {
            // Незалежно від паузи гри (timeScale = 0), щоб інструкція рухалася й під час паузи.
            float time = Time.unscaledTime;
            for (int i = 0; i < cards.Count; i++)
            {
                // Картки трохи зсунуті в часі, щоб не рухалися всі однаково.
                float t = Mathf.Repeat(time / Period + i * 0.13f, 1f);
                var (sketch, art) = cards[i];
                sketch.Begin();
                GuideArt.Frame(sketch);
                art(sketch, t);
                sketch.End();
            }
        }
    }
}
