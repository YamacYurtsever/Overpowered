using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A forced slide to a point (Marx's sickle pulls, his hammer pushes). The server decides; whoever simulates the body
    /// carries it out (a player's own machine, or the server for dummies), like knockback. Walls still stop it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Displacement : NetworkBehaviour
    {
        private Rigidbody2D rb;
        private PlayerController move;
        private CartRider rider;
        private Vector2 to;
        private float endsAt;
        private bool sliding, frozeMove;

        /// <summary>True while being pulled or pushed (on the machine that moves the body).</summary>
        public bool Sliding => sliding;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            move = GetComponent<PlayerController>();
            rider = GetComponent<CartRider>();
        }

        /// <summary>Server: slide this body to `target` over `seconds`.</summary>
        public void Slide(Vector2 target, float seconds)
        {
            if (!IsServer || !IsSpawned) return;
            var health = GetComponent<Health>();
            if (health != null && (health.IsDead || health.Untargetable)) return;
            SlideRpc(target, seconds);
        }

        [Rpc(SendTo.Owner)]
        private void SlideRpc(Vector2 target, float seconds)
        {
            if (rider != null) rider.KnockOff();
            to = target;
            endsAt = Time.time + Mathf.Max(0.02f, seconds);
            if (!sliding && move != null) { frozeMove = !move.Frozen; move.Frozen = true; }
            sliding = true;
        }

        private void FixedUpdate()
        {
            if (!sliding) return;
            float left = endsAt - Time.time;
            Vector2 gap = to - rb.position;
            if (left <= 0f || gap.sqrMagnitude < 0.0025f)
            {
                Stop();
                return;
            }
            rb.linearVelocity = gap / Mathf.Max(left, Time.fixedDeltaTime);
        }

        private void Stop()
        {
            sliding = false;
            rb.linearVelocity = Vector2.zero;
            if (frozeMove && move != null) move.Frozen = false;
            frozeMove = false;
        }

        public override void OnNetworkDespawn() { if (sliding) Stop(); }
    }
}
