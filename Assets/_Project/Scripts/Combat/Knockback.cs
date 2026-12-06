using UnityEngine;

namespace Overpowered
{
    /// <summary>Pushes a Rigidbody2D away from the hit. Strength scales with damage.</summary>
    [RequireComponent(typeof(Health), typeof(Rigidbody2D))]
    public class Knockback : Unity.Netcode.NetworkBehaviour
    {
        [SerializeField] private float strengthPerDamage = 0.5f;
        [SerializeField] private float maxStrength = 12f;

        private Health health;
        private Rigidbody2D rb;

        private void Awake()
        {
            health = GetComponent<Health>();
            rb = GetComponent<Rigidbody2D>();
        }

        private void OnEnable() => health.Damaged += OnDamaged;
        private void OnDisable() => health.Damaged -= OnDamaged;

        private void OnDamaged(float damage, Vector2 dir)
        {
            if (!IsOwner) return; // the owner simulates the body, so the owner applies the push
            float strength = Mathf.Min(damage * strengthPerDamage, maxStrength);
            rb.AddForce(dir * strength, ForceMode2D.Impulse);
        }
    }
}
