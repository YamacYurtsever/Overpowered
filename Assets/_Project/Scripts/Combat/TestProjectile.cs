using UnityEngine;

namespace Overpowered
{
    /// <summary>Temporary projectile for M1 feel testing. Replaced by cards in M2.1.</summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class TestProjectile : MonoBehaviour
    {
        public float damage = 10f;
        public float lifetime = 3f;

        /// <summary>The shooter. Projectiles never hit their own owner.</summary>
        public Transform Owner { get; set; }

        private void Start() => Destroy(gameObject, lifetime);

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (Owner != null && other.transform.IsChildOf(Owner)) return;

            var health = other.GetComponentInParent<Health>();
            if (health != null)
            {
                var dir = ((Vector2)other.transform.position - (Vector2)transform.position).normalized;
                health.TakeDamage(damage, dir);
                Destroy(gameObject);
            }
            else if (!other.isTrigger)
            {
                Destroy(gameObject);
            }
        }
    }
}
