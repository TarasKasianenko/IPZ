using UnityEngine;

namespace IPZ.Slingshot
{
    [RequireComponent(typeof(Rigidbody2D))]
    public class SlingshotBody : MonoBehaviour
    {
        public PieceKind Kind { get; private set; }
        public Rigidbody2D Body { get; private set; }
        public bool Broken { get; private set; }
        public int BrokenBy { get; private set; } = -1;

        SlingshotGame game;
        float breakSpeed;

        public void Init(SlingshotGame owner, PieceKind kind, float speedToBreak)
        {
            game = owner;
            Kind = kind;
            breakSpeed = speedToBreak;
            Body = GetComponent<Rigidbody2D>();
        }

        void OnCollisionEnter2D(Collision2D collision)
        {
            if (Broken || game == null || !game.CanBreak)
                return;
            float speed = collision.relativeVelocity.magnitude;
            var other = collision.rigidbody;
            if (other != null && other.mass < Body.mass * 0.35f)
                speed *= other.mass / (Body.mass * 0.35f);
            if (speed >= breakSpeed)
                Break();
        }

        public void Break()
        {
            if (Broken)
                return;
            Broken = true;
            BrokenBy = game.Shooter;
            game.OnBroken(this);
            gameObject.SetActive(false);
        }
    }
}
