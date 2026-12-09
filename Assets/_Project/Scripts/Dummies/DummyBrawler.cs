using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A training dummy that fights up close (M14). It walks after the nearest player it can see, slower than any agent
    /// so it can be kited, but never farther than its leash from where it was placed. Within reach it punches straight
    /// away (no wind-up), hurting and knocking back every player in front of it, then waits a moment before the next.
    /// Hitting it staggers it. With no one to fight it walks back home. The server moves the body; NetworkTransform shows it everywhere.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Health))]
    public class DummyBrawler : NetworkBehaviour
    {
        [SerializeField] private float sightRange = 6f;
        [Tooltip("It never follows anyone farther than this from where it was placed.")]
        [SerializeField] private float leash = 6f;
        [SerializeField] private float speed = 3.2f;
        [Tooltip("It punches when a player is this close.")]
        [SerializeField] private float reach = 1.4f;
        [SerializeField] private float arc = 110f;
        [SerializeField] private float damage = 8f;
        [Tooltip("Seconds between punches.")]
        [SerializeField] private float swingCooldown = 0.8f;
        [Tooltip("After a hit it stops this long (knockback shows).")]
        [SerializeField] private float hitStagger = 0.3f;
        [SerializeField] private float acceleration = 30f;

        private Rigidbody2D rb;
        private Health health;
        private StatusEffects status;
        private Displacement slide;
        private Vector2 home, facing = Vector2.right;
        private float nextSwingAt, staggerUntil;
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();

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
        }

        public override void OnNetworkDespawn()
        {
            health.Damaged -= OnDamaged;
            health.Revived -= OnRevived;
        }

        private void OnDamaged(float dmg, Vector2 d) => staggerUntil = Time.time + hitStagger;
        private void OnRevived() => nextSwingAt = Time.time + swingCooldown;

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (!DummyAI.CanAct(health, status, slide)) return; // the stun, the slide or death moves it
            if (Time.time < staggerUntil) return;

            Vector2 want = Vector2.zero;
            var target = DummyAI.NearestPlayer(rb.position, sightRange);
            if (target != null && ((Vector2)target.transform.position - home).sqrMagnitude > leash * leash) target = null; // too far from home
            if (target != null)
            {
                Vector2 to = (Vector2)target.transform.position - rb.position;
                if (to.sqrMagnitude > 0.0001f) facing = to.normalized;
                if (to.magnitude <= reach && Time.time >= nextSwingAt) Swing();
                if (to.magnitude > reach * 0.7f) want = facing * speed;
            }
            else
            {
                Vector2 back = home - rb.position;
                if (back.sqrMagnitude > 0.09f) want = back.normalized * speed * 0.7f;
            }
            if (status != null) want *= status.SpeedFactor;
            rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, want, acceleration * Time.fixedDeltaTime);
        }

        private void Swing()
        {
            nextSwingAt = Time.time + swingCooldown;
            bool hit = false;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(rb.position, reach + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || target.Untargetable) continue;
                if (!DummyAI.IsPlayerBody(target) || !hitOnce.Add(target)) continue;
                Vector2 to = (Vector2)target.transform.position - rb.position;
                if (to.sqrMagnitude > 0.0001f && Vector2.Angle(facing, to) > arc * 0.5f + 10f) continue; // behind it
                if (!DummyAI.ClearLine(rb.position, target.transform.position)) continue; // not through a wall
                target.TakeDamage(damage, to.sqrMagnitude > 0.0001f ? to.normalized : facing, Health.NoAttacker);
                hit = true;
            }
            SwungRpc(rb.position, facing, hit);
        }

        // ---------- every machine: what it looks and sounds like ----------

        // Sounds like one of McGregor's jabs, quieter: a light whoosh, and a thump only when it lands
        [Rpc(SendTo.Everyone)]
        private void SwungRpc(Vector2 at, Vector2 dir, bool hit)
        {
            DummyAI.SwingFlash(at, dir, reach, arc);
            AudioManager.Play("swing", at, 0.3f, 1.5f, 0.1f);
            if (hit) AudioManager.Play("club_hit", at, 0.45f, 1.35f, 0.1f);
        }
    }
}
