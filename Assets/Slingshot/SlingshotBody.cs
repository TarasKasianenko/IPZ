using UnityEngine;

namespace IPZ.Slingshot
{
    /// Роль фізичного тіла у грі.
    public enum BodyKind
    {
        Block,      // будівельний блок фортеці (дерево, скло, камінь)
        Target,     // ціль, яку треба збити (світна куля в кольорі власника фортеці)
        Projectile, // снаряд, яким стріляє гравець
    }

    /// Компонент на кожному фізичному об'єкті гри. Рахує «пошкодження» від ударів:
    /// чим сильніший імпульс зіткнення, тим більше здоров'я втрачає тіло. Коли здоров'я
    /// закінчується, тіло повідомляє гру, і та його руйнує (з уламками й звуком).
    [RequireComponent(typeof(Rigidbody))]
    public class SlingshotBody : MonoBehaviour
    {
        // Удари, слабші за цей імпульс, не шкодять: так фортеця не руйнується сама,
        // коли блоки просто стоять один на одному або злегка осідають.
        const float MinImpulse = 0.9f;

        public BodyKind Kind { get; private set; }
        // Гравець, якому належить фортеця з цим тілом (0 або 1); для снаряда це той, хто стріляв.
        public int Owner { get; private set; }
        public float Health { get; private set; }
        // Множник пошкоджень, які це тіло завдає іншим (гострий трикутник б'є сильніше).
        public float DamageMultiplier { get; private set; } = 1f;
        public bool IsDestroyed { get; private set; }
        public Rigidbody Body { get; private set; }

        SlingshotGame game;
        float maxHealth;
        // До цього моменту удари ігноруються: фортеця щойно з'явилася й осідає.
        float armedAt;
        Renderer view;
        MaterialPropertyBlock block;
        Color baseColor;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// Викликається грою одразу після створення об'єкта.
        public void Init(SlingshotGame owner, BodyKind kind, int player, float health, float damageMultiplier, float graceSeconds)
        {
            game = owner;
            Kind = kind;
            Owner = player;
            Health = maxHealth = health;
            DamageMultiplier = damageMultiplier;
            Body = GetComponent<Rigidbody>();
            armedAt = Time.time + graceSeconds;
            view = GetComponentInChildren<Renderer>();
            if (view != null && view.sharedMaterial != null && view.sharedMaterial.HasProperty(BaseColorId))
                baseColor = view.sharedMaterial.GetColor(BaseColorId);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (IsDestroyed || game == null || !game.IsShotInFlight)
                return;

            if (BreakIfOnGround(collision))
                return;

            if (Kind == BodyKind.Projectile || Time.time < armedAt)
                return;

            float impulse = collision.impulse.magnitude / game.ImpactScale;

            // Удар снарядом посилюється його множником (наприклад, трикутник «ріже» сильніше).
            var other = collision.collider.GetComponentInParent<SlingshotBody>();
            if (other != null && other.Kind == BodyKind.Projectile)
                impulse *= other.DamageMultiplier * game.ProjectileImpactBoost;

            float damage = impulse - MinImpulse;
            if (damage <= 0f)
                return;

            Health -= damage;
            game.OnHit(this, damage);
            if (Health <= 0f)
                game.Break(this);
            else
                ShowDamage();
        }

        // Ціль, що докотилася до землі поза польотом, зараховується в наступному польоті, коли фортеця прокинеться.
        void OnCollisionStay(Collision collision)
        {
            if (!IsDestroyed && game != null && game.IsShotInFlight)
                BreakIfOnGround(collision);
        }

        // Ціль, що впала на землю (або на пагорб), вважається збитою незалежно від сили удару.
        bool BreakIfOnGround(Collision collision)
        {
            if (Kind != BodyKind.Target || !game.IsGround(collision.collider))
                return false;
            game.Break(this);
            return true;
        }

        /// Пошкоджене тіло темніє, щоб гравці бачили, що ще один удар його доб'є.
        void ShowDamage()
        {
            if (view == null)
                return;
            block ??= new MaterialPropertyBlock();
            float left = Mathf.Clamp01(Health / maxHealth);
            block.SetColor(BaseColorId, Color.Lerp(baseColor * 0.45f, baseColor, left));
            view.SetPropertyBlock(block);
        }

        /// Гра позначає тіло знищеним перед тим, як прибрати його зі сцени, щоб не рахувати двічі.
        public void MarkDestroyed() => IsDestroyed = true;
    }
}
