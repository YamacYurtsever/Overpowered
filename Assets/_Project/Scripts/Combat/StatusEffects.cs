using System;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Timed status effects. The server decides, then every machine runs the timer locally. Only stun for now.</summary>
    public class StatusEffects : NetworkBehaviour
    {
        private float stunUntil;
        private float slowUntil, slowFactor = 1f;

        public bool IsStunned => Time.time < stunUntil;
        /// <summary>True while riding one of Marx's carts (set on every machine by CartRider). Riders cannot use abilities.</summary>
        public bool Riding { get; set; }
        /// <summary>Skills check this: stunned or riding.</summary>
        public bool NoAbilities => IsStunned || Riding;
        public bool IsSlowed => Time.time < slowUntil;
        /// <summary>1 normally, less while slowed. Movement multiplies its speed by this.</summary>
        public float SpeedFactor => IsSlowed ? slowFactor : 1f;
        public event Action<float> Stunned;
        /// <summary>Thrown up in the air for this long (every machine). StunVisual makes them hop.</summary>
        public event Action<float> Launched;

        /// <summary>Server only. Speed is multiplied by factor (0.5 = half speed) for the duration. The stronger slow wins, and a new hit refreshes the time.</summary>
        public void Slow(float factor, float duration)
        {
            if (!IsServer || !IsSpawned) return;
            var health = GetComponent<Health>();
            if (health != null && health.Untargetable) return;
            SlowRpc(factor, duration);
        }

        [Rpc(SendTo.Everyone)]
        private void SlowRpc(float factor, float duration)
        {
            slowFactor = IsSlowed ? Mathf.Min(slowFactor, factor) : factor;
            slowUntil = Mathf.Max(slowUntil, Time.time + duration);
        }

        /// <summary>Server only. A new stun never shortens one already running.</summary>
        public void Stun(float duration)
        {
            if (!IsServer || !IsSpawned) return;
            var health = GetComponent<Health>();
            if (health != null && health.Untargetable) return;
            StunRpc(duration);
        }

        /// <summary>Server only. Thrown up in the air: stunned for the duration and hopping (McGregor's gorilla).</summary>
        public void Launch(float duration)
        {
            if (!IsServer || !IsSpawned) return;
            var health = GetComponent<Health>();
            if (health != null && (health.Untargetable || health.IsDead)) return;
            LaunchRpc(duration);
        }

        /// <summary>Every machine, on its own copies: this body and `other` trade their stun and slow (Gölge switching halves).</summary>
        public void SwapWith(StatusEffects other)
        {
            if (other == null || other == this) return;
            (stunUntil, other.stunUntil) = (other.stunUntil, stunUntil);
            (slowUntil, other.slowUntil) = (other.slowUntil, slowUntil);
            (slowFactor, other.slowFactor) = (other.slowFactor, slowFactor);
        }

        [Rpc(SendTo.Everyone)]
        private void LaunchRpc(float duration)
        {
            stunUntil = Mathf.Max(stunUntil, Time.time + duration);
            Stunned?.Invoke(duration);
            Launched?.Invoke(duration);
            AudioManager.Play("stun", transform.position, 0.8f);
        }

        [Rpc(SendTo.Everyone)]
        private void StunRpc(float duration)
        {
            stunUntil = Mathf.Max(stunUntil, Time.time + duration);
            Stunned?.Invoke(duration);
            AudioManager.Play("stun", transform.position, 0.8f);
        }
    }
}
