using System;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Timed status effects. The server decides, then every machine runs the timer locally. Only stun for now.</summary>
    public class StatusEffects : NetworkBehaviour
    {
        private float stunUntil;

        public bool IsStunned => Time.time < stunUntil;
        public event Action<float> Stunned;

        /// <summary>Server only. A new stun never shortens one already running.</summary>
        public void Stun(float duration)
        {
            if (!IsServer || !IsSpawned) return;
            var health = GetComponent<Health>();
            if (health != null && health.Untargetable) return;
            StunRpc(duration);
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
