using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A training dummy that charges (M14). When a player it can see comes near, it plants its feet and shows an orange
    /// lane toward them that fills up, then rushes along it in a straight line, and stops on the first player it
    /// runs into, hurting them and knocking them back. A charge that slams into a wall dazes it (a stun), so baiting it into one is the counter.
    /// Nothing but a stun, a pull or a push stops it mid-charge. Between charges it walks back to where it was placed and
    /// will not chase past its leash. The server moves the body; NetworkTransform shows it everywhere.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Health))]
    public class DummyCharger : NetworkBehaviour
    {
        [Tooltip("How near a player must be for it to start a charge.")]
        [SerializeField] private float sightRange = 6f;
        [Tooltip("It never starts a charge farther than this from where it was placed.")]
        [SerializeField] private float leash = 4f;
        [SerializeField] private float windup = 0.7f;
        [SerializeField] private float chargeSpeed = 13f;
        [SerializeField] private float chargeDistance = 5.5f;
        [SerializeField] private float damage = 18f;
        [SerializeField] private float hitRadius = 0.6f;
        [Tooltip("Standing still after a charge (an opening to hit it).")]
        [SerializeField] private float recover = 1f;
        [Tooltip("Dazed this long when a charge ends in a wall.")]
        [SerializeField] private float wallDaze = 1.5f;
        [SerializeField] private float cooldown = 1.5f;
        [SerializeField] private float walkSpeed = 2.2f;
        [SerializeField] private float hitStagger = 0.25f;
        [SerializeField] private Color warnColor = new Color(1f, 0.6f, 0.15f);

        private enum Phase { Idle, Windup, Charging, Recover }

        private Rigidbody2D rb;
        private Health health;
        private StatusEffects status;
        private Displacement slide;
        private Phase phase;
        private Vector2 home, dir, chargeFrom, lastPos;
        private float phaseEnds, readyAt, staggerUntil;
        private int stalled;
        private readonly HashSet<Health> hitThisCharge = new HashSet<Health>();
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
            readyAt = Time.time + Random.Range(0.5f, cooldown + 0.5f);
        }

        public override void OnNetworkDespawn()
        {
            health.Damaged -= OnDamaged;
            health.Revived -= OnRevived;
        }

        private void OnDamaged(float dmg, Vector2 d) { if (phase != Phase.Charging) staggerUntil = Time.time + hitStagger; }
        private void OnRevived() { phase = Phase.Idle; readyAt = Time.time + cooldown; }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (!DummyAI.CanAct(health, status, slide))
            {
                if (phase == Phase.Windup || phase == Phase.Charging) { phase = Phase.Idle; readyAt = Time.time + cooldown; }
                return; // the stun, the slide or death moves it
            }

            switch (phase)
            {
                case Phase.Idle: Idle(); break;
                case Phase.Windup:
                    rb.linearVelocity = Vector2.zero;
                    if (Time.time >= phaseEnds) StartCharge();
                    break;
                case Phase.Charging: Charge(); break;
                case Phase.Recover:
                    rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, Vector2.zero, 40f * Time.fixedDeltaTime);
                    if (Time.time >= phaseEnds) { phase = Phase.Idle; readyAt = Time.time + cooldown; }
                    break;
            }
        }

        private void Idle()
        {
            if (Time.time < staggerUntil) return; // knockback shows
            bool nearHome = (rb.position - home).sqrMagnitude <= leash * leash;
            if (Time.time >= readyAt && nearHome)
            {
                var target = DummyAI.NearestPlayer(rb.position, sightRange);
                if (target != null)
                {
                    Vector2 to = (Vector2)target.transform.position - rb.position;
                    dir = to.sqrMagnitude > 0.0001f ? to.normalized : Vector2.right;
                    phase = Phase.Windup;
                    phaseEnds = Time.time + windup;
                    rb.linearVelocity = Vector2.zero;
                    WarnRpc(rb.position, dir, LaneLength(rb.position, dir));
                    return;
                }
            }
            // walk back home between charges
            Vector2 back = home - rb.position;
            Vector2 want = back.sqrMagnitude > 0.09f ? back.normalized * walkSpeed * (status != null ? status.SpeedFactor : 1f) : Vector2.zero;
            rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, want, 30f * Time.fixedDeltaTime);
        }

        // how far it would run before a wall stops it (for the warning lane)
        private float LaneLength(Vector2 from, Vector2 d)
        {
            float best = chargeDistance;
            foreach (var hit in Physics2D.CircleCastAll(from, 0.3f, d, chargeDistance))
            {
                var c = hit.collider;
                if (c.isTrigger || c.attachedRigidbody != null) continue;
                best = Mathf.Min(best, hit.distance);
            }
            return best + 0.3f;
        }

        private void StartCharge()
        {
            phase = Phase.Charging;
            chargeFrom = lastPos = rb.position;
            stalled = 0;
            hitThisCharge.Clear();
            phaseEnds = Time.time + chargeDistance / chargeSpeed + 0.25f;
            ChargeFxRpc(rb.position);
        }

        private void Charge()
        {
            rb.linearVelocity = dir * chargeSpeed * (status != null ? status.SpeedFactor : 1f);

            overlaps.Clear();
            Physics2D.OverlapCircle(rb.position, hitRadius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || target.Untargetable) continue;
                if (!DummyAI.IsPlayerBody(target) || !hitThisCharge.Add(target)) continue;
                target.TakeDamage(damage, dir, Health.NoAttacker);
            }
            if (hitThisCharge.Count > 0) { EndCharge(false); return; } // it stops on whoever it hits (their knockback sends them off)

            // a wall: it barely moved since the last step
            float moved = (rb.position - lastPos).magnitude;
            lastPos = rb.position;
            stalled = moved < chargeSpeed * Time.fixedDeltaTime * 0.25f ? stalled + 1 : 0;
            bool hitWall = stalled >= 2;
            bool done = hitWall || (rb.position - chargeFrom).sqrMagnitude >= chargeDistance * chargeDistance || Time.time >= phaseEnds;
            if (done) EndCharge(hitWall);
        }

        private void EndCharge(bool intoWall)
        {
            rb.linearVelocity = Vector2.zero;
            phase = Phase.Recover;
            phaseEnds = Time.time + recover;
            if (!intoWall) return;
            BonkRpc(rb.position);
            status?.Stun(wallDaze);
            phaseEnds = Time.time + Mathf.Max(recover, wallDaze);
        }

        // ---------- every machine: what it looks and sounds like ----------

        [Rpc(SendTo.Everyone)]
        private void WarnRpc(Vector2 from, Vector2 d, float length)
        {
            DummyAI.WarnLine(from, d, length, hitRadius * 2f, warnColor, windup); // the lane is the warning: no beep
        }

        [Rpc(SendTo.Everyone)]
        private void ChargeFxRpc(Vector2 at) => AudioManager.Play("dash", at, 0.3f, 0.8f, 0.08f);

        [Rpc(SendTo.Everyone)]
        private void BonkRpc(Vector2 at) => AudioManager.Play("club_hit", at, 0.45f, 0.7f, 0.08f);
    }
}
