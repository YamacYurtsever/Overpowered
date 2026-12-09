using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A training dummy that walks (M14 strafer; a moving shooter has one too). The server picks a random spot inside its
    /// patch (a circle around where it was placed), walks there, waits a moment and picks another, sometimes turning
    /// early so it cannot be read. It stops while stunned, pulled or pushed, slows when slowed, and staggers for a moment
    /// when hit so knockback still shows. The server moves the body; NetworkTransform shows it everywhere.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Health))]
    public class DummyMover : NetworkBehaviour
    {
        [SerializeField] private float speed = 2.6f;
        [Tooltip("How far from where it was placed it may walk.")]
        [SerializeField] private float patchRadius = 3f;
        [SerializeField] private float pauseMin = 0.15f;
        [SerializeField] private float pauseMax = 0.7f;
        [Tooltip("Chance per second to give up on the current spot and turn somewhere else.")]
        [SerializeField] private float jukeChance = 0.6f;
        [Tooltip("After a hit it stops steering this long, so knockback moves it.")]
        [SerializeField] private float hitStagger = 0.25f;
        [SerializeField] private float acceleration = 30f;

        private Rigidbody2D rb;
        private Health health;
        private StatusEffects status;
        private Displacement slide;
        private Vector2 home, goal;
        private float waitUntil, staggerUntil, stuckCheckAt;
        private Vector2 stuckFrom;

        /// <summary>Server: while true it stands still (a shooter holding still to aim).</summary>
        public bool Hold { get; set; }

        public float PatchRadius => patchRadius;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            slide = GetComponent<Displacement>();
        }

        public override void OnNetworkSpawn()
        {
            home = transform.position;
            if (!IsServer) return;
            health.Damaged += OnDamaged;
            health.Revived += OnRevived;
            PickGoal();
        }

        public override void OnNetworkDespawn()
        {
            health.Damaged -= OnDamaged;
            health.Revived -= OnRevived;
        }

        private void OnDamaged(float damage, Vector2 dir) => staggerUntil = Time.time + hitStagger;
        private void OnRevived() { Hold = false; waitUntil = Time.time + 0.5f; PickGoal(); }

        private void PickGoal()
        {
            // a spot a little away from where it stands, so every leg is a real move
            Vector2 here = rb != null ? rb.position : (Vector2)transform.position;
            for (int i = 0; i < 8; i++)
            {
                goal = home + Random.insideUnitCircle * patchRadius;
                if ((goal - here).sqrMagnitude > patchRadius * patchRadius * 0.25f) break;
            }
            stuckFrom = here;
            stuckCheckAt = Time.time + 0.6f;
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (!DummyAI.CanAct(health, status, slide) || Time.time < staggerUntil) return; // the hit, stun or slide moves it

            Vector2 want = Vector2.zero;
            if (!Hold && Time.time >= waitUntil)
            {
                Vector2 to = goal - rb.position;
                bool arrived = to.sqrMagnitude < 0.04f;
                bool juke = Random.value < jukeChance * Time.fixedDeltaTime;
                bool stuck = false;
                if (Time.time >= stuckCheckAt)
                {
                    stuck = (rb.position - stuckFrom).sqrMagnitude < 0.04f; // a wall or someone in the way
                    stuckFrom = rb.position;
                    stuckCheckAt = Time.time + 0.6f;
                }
                if (arrived || juke || stuck)
                {
                    if (arrived) waitUntil = Time.time + Random.Range(pauseMin, pauseMax);
                    PickGoal();
                }
                else want = to.normalized * speed * (status != null ? status.SpeedFactor : 1f);
            }
            rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, want, acceleration * Time.fixedDeltaTime);
        }
    }
}
