using System;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Hit points plus a damage event. Server-authoritative once networking lands (M3).</summary>
    [DefaultExecutionOrder(-100)] // initialize before anything that reads Current in OnEnable
    public class Health : MonoBehaviour
    {
        [SerializeField] private float maxHealth = 100f;

        public float Max => maxHealth;
        public float Current { get; private set; }
        public bool IsDead { get; private set; }

        /// <summary>damage, hit direction (normalized, points away from the attacker).</summary>
        public event Action<float, Vector2> Damaged;
        public event Action Died;
        public event Action Revived;

        private void Awake() => Current = maxHealth;

        public void TakeDamage(float damage, Vector2 hitDirection)
        {
            if (IsDead || damage <= 0f) return;
            Current = Mathf.Max(0f, Current - damage);
            Damaged?.Invoke(damage, hitDirection);
            if (Current <= 0f)
            {
                IsDead = true;
                Died?.Invoke();
            }
        }

        public void ResetHealth()
        {
            Current = maxHealth;
            IsDead = false;
            Revived?.Invoke();
        }
    }
}
