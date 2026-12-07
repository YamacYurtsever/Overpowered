using System;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Hit points, server-authoritative. Only the server changes health; every client gets the new value,
    /// and hit / death / revive events fire on all machines so each one can play its own feedback.
    /// </summary>
    [DefaultExecutionOrder(-100)] // initialize before anything that reads Current in OnEnable
    public class Health : NetworkBehaviour
    {
        [SerializeField] private float maxHealth = 100f;

        private readonly NetworkVariable<float> current = new NetworkVariable<float>(100f);
        private readonly NetworkVariable<bool> dead = new NetworkVariable<bool>(false);

        public const ulong NoAttacker = ulong.MaxValue;
        /// <summary>Server: client id of whoever last hurt this (for the kill feed).</summary>
        public ulong LastAttacker { get; private set; } = NoAttacker;

        public float Max => maxHealth;

        /// <summary>Server: damage taken is multiplied by this (McGregor's gorilla takes less).</summary>
        public float DamageTaken { get; set; } = 1f;

        /// <summary>Server: while true nothing can hurt or stun this (Miley's dash).</summary>
        public bool Untargetable { get; set; }

        // Server: attackers who cannot hurt this, until a time (Memo's believers)
        private readonly System.Collections.Generic.Dictionary<ulong, float> immuneUntil = new System.Collections.Generic.Dictionary<ulong, float>();

        /// <summary>Server: damage from this attacker is ignored for a while.</summary>
        public void GrantImmunity(ulong attacker, float seconds)
        {
            if (!IsServer || attacker == NoAttacker) return;
            immuneUntil[attacker] = Mathf.Max(immuneUntil.TryGetValue(attacker, out float t) ? t : 0f, Time.time + seconds);
        }

        /// <summary>Server: true while damage from this attacker is ignored.</summary>
        public bool IsImmuneTo(ulong attacker) =>
            attacker != NoAttacker && immuneUntil.TryGetValue(attacker, out float until) && Time.time < until;
        public float Current => IsSpawned ? current.Value : maxHealth;
        public bool IsDead => IsSpawned && dead.Value;

        /// <summary>damage, hit direction (normalized, points away from the attacker). Fires on every machine.</summary>
        public event Action<float, Vector2> Damaged;
        /// <summary>The health value changed (damage or reset), on every machine.</summary>
        public event Action Changed;
        public event Action Died;
        public event Action Revived;
        /// <summary>Raised on every machine for any Health (the audio uses these).</summary>
        public static event Action<Health, float> AnyDamaged;
        public static event Action<Health> AnyDied;

        public override void OnNetworkSpawn()
        {
            current.OnValueChanged += OnCurrentChanged;
            dead.OnValueChanged += OnDeadChanged;
            if (IsServer) current.Value = maxHealth;
            else if (dead.Value) Died?.Invoke(); // joined late to someone already dead
        }

        public override void OnNetworkDespawn()
        {
            current.OnValueChanged -= OnCurrentChanged;
            dead.OnValueChanged -= OnDeadChanged;
        }

        private void OnCurrentChanged(float _, float __) => Changed?.Invoke();

        private void OnDeadChanged(bool was, bool now)
        {
            if (now) { Died?.Invoke(); AnyDied?.Invoke(this); }
            else Revived?.Invoke();
        }

        /// <summary>Server only: clients that call this are ignored.</summary>
        public void TakeDamage(float damage, Vector2 hitDirection, ulong attacker = NoAttacker)
        {
            if (!IsServer || !IsSpawned || dead.Value || damage <= 0f || Untargetable || IsImmuneTo(attacker)) return;
            if (attacker != NoAttacker) LastAttacker = attacker;
            damage *= DamageTaken;
            current.Value = Mathf.Max(0f, current.Value - damage);
            DamagedRpc(damage, hitDirection);
            if (current.Value <= 0f) dead.Value = true;
        }

        [Rpc(SendTo.Everyone)]
        private void DamagedRpc(float damage, Vector2 hitDirection)
        {
            Damaged?.Invoke(damage, hitDirection);
            AnyDamaged?.Invoke(this, damage);
        }

        /// <summary>Server only: restores up to `amount` health. Returns how much was actually healed.</summary>
        public float Heal(float amount)
        {
            if (!IsServer || !IsSpawned || dead.Value || amount <= 0f) return 0f;
            float before = current.Value;
            current.Value = Mathf.Min(maxHealth, before + amount);
            return current.Value - before;
        }

        /// <summary>Server only.</summary>
        public void ResetHealth()
        {
            if (!IsServer) return;
            LastAttacker = NoAttacker;
            immuneUntil.Clear();
            current.Value = maxHealth;
            dead.Value = false;
        }
    }
}
