using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Miyako's Secondary (right click): she flies from bubble to bubble, always to the nearest one left, popping each
    /// as she reaches it, and nothing can hurt her until it ends. A bubble that pops or fades while she is on her way
    /// is still flown to.
    ///
    /// The server runs the dash on its own copy of her position, so the route and the damage never depend on where
    /// any one machine thinks she is. It sends each stop to everyone, and her owner flies the same stops at the same speed.
    /// </summary>
    public class BubbleDash : NetworkBehaviour, ISkillCooldown, IResetCooldown, ISkillAvailable
    {
        [SerializeField] private float cooldown = 6f;
        [SerializeField] private float speed = 20f;
        [Tooltip("Damage to each enemy she flies through (once per enemy per dash).")]
        [SerializeField] private float contactDamage = 30f;
        [SerializeField] private float contactRadius = 0.6f;
        [SerializeField] private float maxDuration = 8f;
        [Tooltip("She stays untargetable this long after the server's dash ends, to cover the delay to her own machine.")]
        [SerializeField] private float graceTime = 0.25f;

        private BubbleKit kit;
        private Health health;
        private StatusEffects status;
        private PlayerController move;
        private PlayerAim aim;
        private Rigidbody2D rb;
        private NetPlayer player;

        // Every machine
        public bool Dashing { get; private set; }
        private float nextAfterimage;

        // Owner
        private readonly Queue<Vector2> stops = new Queue<Vector2>();
        private bool ownerFlying, endReceived;
        private float readyAt;

        // Server
        private bool serverDashing;
        private Vector2 simPos, target;
        private int targetId = -1;
        private float serverReadyAt, dashEndsBy, untargetableUntil;
        private readonly HashSet<int> visited = new HashSet<int>();
        private readonly HashSet<Health> touched = new HashSet<Health>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();

        public float CooldownDuration => cooldown;
        public float Speed => speed;
        public float ContactDamage => contactDamage;
        public float GraceTime => graceTime;
        public float CooldownRemaining => ownerFlying ? cooldown : Mathf.Max(0f, readyAt - Time.time);

        private void Awake()
        {
            kit = GetComponent<BubbleKit>();
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            move = GetComponent<PlayerController>();
            aim = GetComponent<PlayerAim>();
            rb = GetComponent<Rigidbody2D>();
            player = GetComponent<NetPlayer>();
        }

        public bool Available => kit.Count > 0 && !Dashing;

        private bool CanStart => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && kit.Count > 0;

        private void Update()
        {
            if (IsOwner && IsSpawned && !ownerFlying && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame
                && Time.time >= readyAt && CanStart && !InputGate.Blocked)
            {
                DashRpc(rb.position);
            }

            if (IsServer) ServerStep(Time.deltaTime);
            if (Dashing) Afterimages();
        }

        // ---------- server ----------

        [Rpc(SendTo.Server)]
        private void DashRpc(Vector2 from)
        {
            if (serverDashing || !CanStart || Time.time < serverReadyAt - 0.2f) return;
            serverDashing = true;
            simPos = Vector2.Distance(from, transform.position) < 1.5f ? from : (Vector2)transform.position;
            visited.Clear();
            touched.Clear();
            health.Untargetable = true;
            untargetableUntil = float.MaxValue;
            dashEndsBy = Time.time + maxDuration;
            StartedRpc(simPos);
            NextStop();
        }

        private void NextStop()
        {
            // The nearest bubble she has not been to yet, aimed at where it will be when she gets there
            BubbleKit.Bubble best = null;
            float bestDist = float.MaxValue;
            double now = kit.Now;
            foreach (var b in kit.Bubbles)
            {
                if (b.gone || visited.Contains(b.id)) continue;
                float d = Vector2.Distance(simPos, b.PositionAt((float)(now - b.born)));
                if (d < bestDist) { bestDist = d; best = b; }
            }
            if (best == null) { Finish(); return; }

            float arrive = (float)(now - best.born) + bestDist / speed;
            target = best.PositionAt(Mathf.Min(arrive, best.life));
            targetId = best.id;
            visited.Add(best.id);
            StopRpc(target);
        }

        private void ServerStep(float dt)
        {
            if (!serverDashing)
            {
                if (health.Untargetable && Time.time >= untargetableUntil) health.Untargetable = false;
                return;
            }

            simPos = Vector2.MoveTowards(simPos, target, speed * dt);
            TouchEnemies();

            if (Time.time > dashEndsBy) { Finish(); return; }
            if ((simPos - target).sqrMagnitude < 0.0004f)
            {
                kit.Pop(targetId, true); // does nothing if it already popped or faded
                NextStop();
            }
        }

        private void TouchEnemies()
        {
            overlaps.Clear();
            Physics2D.OverlapCircle(simPos, contactRadius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || !touched.Add(target)) continue;
                Vector2 away = (Vector2)target.transform.position - simPos;
                target.TakeDamage(contactDamage, away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up, OwnerClientId);
            }
        }

        private void Finish()
        {
            serverDashing = false;
            untargetableUntil = Time.time + graceTime;
            serverReadyAt = Time.time + cooldown;
            EndedRpc();
        }

        // ---------- everyone ----------

        [Rpc(SendTo.Everyone)]
        private void StartedRpc(Vector2 from)
        {
            Dashing = true;
            AudioManager.Play("dash", from, 0.9f);
            if (!IsOwner) return;
            stops.Clear();
            ownerFlying = true;
            endReceived = false;
            move.Frozen = true;
            rb.linearVelocity = Vector2.zero;
            rb.bodyType = RigidbodyType2D.Kinematic; // flies over walls between bubbles
        }

        [Rpc(SendTo.Everyone)]
        private void StopRpc(Vector2 stop)
        {
            if (IsOwner && ownerFlying) stops.Enqueue(stop);
        }

        [Rpc(SendTo.Everyone)]
        private void EndedRpc()
        {
            if (!IsOwner) Dashing = false;
            else endReceived = true; // the owner lands once it has flown every stop
        }

        private void FixedUpdate()
        {
            if (!IsOwner || !ownerFlying) return;
            if (stops.Count > 0)
            {
                Vector2 next = Vector2.MoveTowards(rb.position, stops.Peek(), speed * Time.fixedDeltaTime);
                rb.MovePosition(next);
                if ((next - stops.Peek()).sqrMagnitude < 0.0004f) stops.Dequeue();
            }
            else if (endReceived) Land();
        }

        private void Land()
        {
            ownerFlying = false;
            Dashing = false;
            move.Frozen = false;
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.linearVelocity = Vector2.zero;
            readyAt = Time.time + cooldown;
        }

        // Fading copies of her body in her color, so the route is easy to follow
        private void Afterimages()
        {
            if (Time.time < nextAfterimage || aim == null || aim.Body == null) return;
            nextAfterimage = Time.time + 0.035f;
            var go = new GameObject("Afterimage", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = aim.Body.transform.position;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = aim.Body.sprite;
            sr.flipX = aim.Body.flipX;
            sr.sortingOrder = 8;
            Color c = player != null ? player.Color : Color.white;
            sr.color = new Color(c.r, c.g, c.b, 0.55f);
            go.AddComponent<FadeAway>().Begin(1f, 1f, 0.25f);
        }

        // Body is see-through while untargetable
        private void LateUpdate()
        {
            if (aim == null || aim.Body == null || health.IsDead) return;
            var c = aim.Body.color;
            aim.Body.color = new Color(c.r, c.g, c.b, Dashing ? 0.45f : 1f);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) health.Untargetable = false;
        }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }
    }
}
