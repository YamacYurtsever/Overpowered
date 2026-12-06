using System;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Timed status effects on an entity. Only stun for now; more (invisible, untargetable, ...) land with later agents.</summary>
    public class StatusEffects : MonoBehaviour
    {
        private float stunUntil;

        public bool IsStunned => Time.time < stunUntil;
        public event Action<float> Stunned;

        /// <summary>Stuns for the given time. A new stun never shortens one already running.</summary>
        public void Stun(float duration)
        {
            stunUntil = Mathf.Max(stunUntil, Time.time + duration);
            Stunned?.Invoke(duration);
        }
    }
}
