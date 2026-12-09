using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Arda's Secondary (right click): he puts on a scuba mask and dives. Underwater he cannot be hurt but everyone can
    /// still see him: darker, lying flat as if swimming, with a ripple around him. He cannot attack while under.
    /// Right click again comes up early, otherwise he comes up when the time runs out, as a shark that bites everyone
    /// around him. Underwater he swims through walls and players (but stays in the arena), and comes up in the
    /// nearest open spot.
    /// Any kill he makes (a player or a training dummy, with any of his attacks, the bite included) makes the dive ready
    /// again at once. A kill while he is still under means no cooldown when he comes up.
    /// </summary>
    public class ScubaDive : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset
    {
        [SerializeField] private Sprite maskSprite;
        [SerializeField] private Sprite sharkOpen;
        [SerializeField] private Sprite sharkBite;
        [SerializeField] private Sprite circle;
        [SerializeField] private Sprite ring;
        [SerializeField] private float maxDuration = 2.5f;
        [Tooltip("Starts when he comes up.")]
        [SerializeField] private float cooldown = 10f;
        [SerializeField] private float biteRadius = 1.5f;
        [SerializeField] private float biteDamage = 25f;
        [Tooltip("He swims toward the cursor on his own, faster the longer he stays under: from this times his speed...")]
        [SerializeField] private float swimSpeedStart = 1.25f;
        [Tooltip("...to this, at the end of the longest dive.")]
        [SerializeField] private float swimSpeedEnd = 2.5f;

        private static readonly Color Underwater = new Color(0.42f, 0.58f, 0.78f);

        private readonly NetworkVariable<bool> diving = new NetworkVariable<bool>(false);
        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private float readyAt, serverReadyAt, serverEndsAt;
        private SpriteRenderer mask, water, ripple;
        private Collider2D bodyCollider;
        private Rigidbody2D rb;
        private bool needsFreeSpot;
        private const float Clearance = 0.38f;
        private bool shown;
        private bool serverFreeNext, ownerFreeNext; // a kill while under: no cooldown when he comes up
        private readonly System.Collections.Generic.List<Collider2D> overlaps = new System.Collections.Generic.List<Collider2D>();
        private readonly System.Collections.Generic.HashSet<Health> hitOnce = new System.Collections.Generic.HashSet<Health>();

        public bool Diving => diving.Value;
        /// <summary>His speed multiplier right now (applied by GolfSwing, which also owns the spin slowdown).</summary>
        public float SpeedFactor => diving.Value ? Mathf.Lerp(swimSpeedStart, swimSpeedEnd, Mathf.Clamp01((Time.time - localDiveStart) / maxDuration)) : 1f;
        public float SwimSpeedStart => swimSpeedStart;
        public float SwimSpeedEnd => swimSpeedEnd;
        private float localDiveStart;
        private PlayerController move;
        public float CooldownDuration => cooldown;
        public float CooldownRemaining => diving.Value ? 0f : Mathf.Max(0f, readyAt - Time.time);
        public float MaxDuration => maxDuration;
        public float BiteDamage => biteDamage;
        public float BiteRadius => biteRadius;
        public float TimeLeft => diving.Value ? Mathf.Max(0f, localEndsAt - Time.time) : 0f;
        private float localEndsAt;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            bodyCollider = GetComponent<Collider2D>();
            move = GetComponent<PlayerController>();
            rb = GetComponent<Rigidbody2D>();
        }

        public override void OnNetworkSpawn()
        {
            diving.OnValueChanged += OnDiving;
            if (IsServer) { health.Died += OnDied; Health.AnyDied += OnAnyDied; }
            BuildVisuals();
        }

        public override void OnNetworkDespawn()
        {
            if (move != null) move.Steer = null;
            diving.OnValueChanged -= OnDiving;
            if (IsServer) { health.Died -= OnDied; Health.AnyDied -= OnAnyDied; }
        }

        private void OnDiving(bool was, bool now)
        {
            if (now) { localEndsAt = Time.time + maxDuration; localDiveStart = Time.time; }
            if (was && !now && IsOwner)
            {
                readyAt = ownerFreeNext ? 0f : Time.time + cooldown; // the cooldown starts when he comes up
                ownerFreeNext = false;
                needsFreeSpot = true;           // he may be inside a wall or someone
            }
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (IsOwner && IsSpawned && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame && !InputGate.Blocked)
            {
                if (diving.Value) SurfaceRpc();
                else if (Time.time >= readyAt && CanAct) DiveRpc();
            }
            if (IsServer && diving.Value && Time.time >= serverEndsAt) Surface(true);
            // Under water he does not walk: he keeps swimming toward the cursor until he comes up
            if (IsOwner && move != null) move.Steer = diving.Value && !health.IsDead ? aim.AimDirection : (Vector2?)null;
            // A trigger collider passes through walls and players, on every machine (others are not pushed by him either)
            if (bodyCollider != null) bodyCollider.isTrigger = diving.Value;
        }

        // The owner moves him: keep him in the arena while under, and out of walls once he is up
        private void FixedUpdate()
        {
            if (!IsOwner || !IsSpawned || rb == null) return;
            if (diving.Value && Arena.Instance != null)
            {
                Vector2 inside = Arena.Instance.Clamp(rb.position, Clearance);
                if (inside != rb.position) rb.position = inside;
            }
            if (needsFreeSpot && !diving.Value)
            {
                needsFreeSpot = false;
                Vector2 free = FreeSpot(rb.position);
                if (free != rb.position) { rb.position = free; transform.position = free; rb.linearVelocity = Vector2.zero; }
            }
        }

        // The nearest spot around `p` where he fits: rings outward until nothing solid is there
        private Vector2 FreeSpot(Vector2 p)
        {
            if (IsFree(p)) return p;
            for (float r = 0.25f; r <= 6f; r += 0.25f)
            {
                int steps = Mathf.Max(8, Mathf.CeilToInt(r * 12f));
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    Vector2 q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    if (Arena.Instance != null && Arena.Instance.Clamp(q, Clearance) != q) continue;
                    if (IsFree(q)) return q;
                }
            }
            return p;
        }

        private bool IsFree(Vector2 p)
        {
            foreach (var col in Physics2D.OverlapCircleAll(p, Clearance))
            {
                if (col.isTrigger || col.transform.IsChildOf(transform)) continue;
                return false; // a wall, a mountain or another player
            }
            return true;
        }

        [Rpc(SendTo.Server)]
        private void DiveRpc()
        {
            if (diving.Value || !CanAct || Time.time < serverReadyAt - 0.2f) return;
            diving.Value = true;
            health.Untargetable = true;
            serverEndsAt = Time.time + maxDuration;
            DivedRpc();
        }

        [Rpc(SendTo.Server)]
        private void SurfaceRpc() { if (diving.Value) Surface(true); }

        /// <summary>Server: up he comes, biting everyone around him (unless he died down there).</summary>
        private void Surface(bool bite)
        {
            if (!diving.Value) return;
            diving.Value = false;
            health.Untargetable = false;
            serverReadyAt = serverFreeNext ? 0f : Time.time + cooldown;
            serverFreeNext = false;
            if (!bite) return;

            Vector2 at = transform.position;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(at, biteRadius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || !hitOnce.Add(target)) continue;
                Vector2 away = (Vector2)target.transform.position - at;
                target.TakeDamage(biteDamage, away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up, OwnerClientId);
            }
            SurfacedRpc(at);
        }

        private void OnDied() => Surface(false);

        // Server: a kill by him (a player or a dummy) makes the dive ready again
        private void OnAnyDied(Health who)
        {
            if (who == health || who.LastAttacker != OwnerClientId || who.GetComponent<AdaDog>() != null) return;   // Ada's dogs are not kills
            if (diving.Value) serverFreeNext = true;
            else serverReadyAt = 0f;
            DiveResetRpc();
        }

        // The owner may still think he is under (the bite's kill can arrive before the end of the dive does)
        [Rpc(SendTo.Owner)]
        private void DiveResetRpc()
        {
            if (diving.Value) ownerFreeNext = true;
            else readyAt = 0f;
        }

        public void ResetForMatch() { serverFreeNext = false; Surface(false); readyAt = 0f; serverReadyAt = 0f; }

        // ---------- what everyone sees ----------

        [Rpc(SendTo.Everyone)]
        private void DivedRpc()
        {
            Splash(transform.position, 1.6f);
            AudioManager.Play("dive", transform.position, 0.9f);
        }

        [Rpc(SendTo.Everyone)]
        private void SurfacedRpc(Vector2 at)
        {
            Splash(at, biteRadius * 2f);
            var go = new GameObject("Shark", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at + new Vector2(0f, 0.3f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sharkOpen;
            sr.sortingOrder = 22;
            SpriteOutline.Add(sr, NetPlayer.ColorOf(OwnerClientId), true, 0.03f); // whose shark it is, with several Ardas
            go.AddComponent<SharkFx>().Begin(sharkBite);
            AudioManager.Play("shark", at, 1f);
            if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(0.3f);
        }

        private void Splash(Vector2 at, float size)
        {
            var go = new GameObject("Splash", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = ring;
            sr.color = new Color(0.6f, 0.85f, 1f, 0.9f);
            sr.sortingOrder = 9;
            go.AddComponent<FadeAway>().Begin(size * 0.5f, size, 0.35f);
        }

        private void BuildVisuals()
        {
            if (aim.Body == null || mask != null) return;
            var m = new GameObject("Scuba Mask", typeof(SpriteRenderer));
            m.transform.SetParent(aim.Body.transform, false);
            mask = m.GetComponent<SpriteRenderer>();
            mask.sprite = maskSprite;
            mask.sortingOrder = aim.Body.sortingOrder + 1;
            mask.enabled = false;

            var w = new GameObject("Water", typeof(SpriteRenderer));
            w.transform.SetParent(transform, false);
            w.transform.localPosition = new Vector3(0f, -0.1f, 0f);
            water = w.GetComponent<SpriteRenderer>();
            water.sprite = circle;
            water.color = new Color(0.3f, 0.6f, 0.95f, 0.4f);
            water.sortingOrder = 2;
            water.enabled = false;

            var r = new GameObject("Ripple", typeof(SpriteRenderer));
            r.transform.SetParent(transform, false);
            r.transform.localPosition = new Vector3(0f, -0.1f, 0f);
            ripple = r.GetComponent<SpriteRenderer>();
            ripple.sprite = ring;
            ripple.sortingOrder = 3;
            ripple.enabled = false;
        }

        // Underwater look, applied after everything else has set the body for this frame
        private void LateUpdate()
        {
            if (aim.Body == null || mask == null) return;
            bool on = IsSpawned && diving.Value && !health.IsDead;
            var body = aim.Body;
            if (on)
            {
                bool left = body.flipX;
                // Lying flat and swimming head first toward the pointer (everyone sees his aim)
                Vector2 dir = aim.AimDirection;
                body.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
                body.transform.localPosition = new Vector3(0f, -0.15f, 0f);
                body.color = Underwater;
                mask.flipX = left;
                if (aim.Weapon != null) aim.Weapon.gameObject.SetActive(false);
                // The pool is an oval stretched along his body, so it turns with him
                var poolTurn = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
                water.transform.localRotation = poolTurn;
                ripple.transform.localRotation = poolTurn;
                float t = Mathf.Repeat(Time.time / 0.8f, 1f);
                water.transform.localScale = new Vector3(1.5f, 0.75f, 1f) * (1f + 0.05f * Mathf.Sin(Time.time * 5f));
                ripple.transform.localScale = new Vector3(1.2f, 0.6f, 1f) * Mathf.Lerp(0.7f, 1.8f, t);
                ripple.color = new Color(0.75f, 0.92f, 1f, 0.8f * (1f - t));
            }
            if (on == shown) return;
            shown = on;
            mask.enabled = water.enabled = ripple.enabled = on;
            if (!on)
            {
                body.transform.localRotation = Quaternion.identity;
                body.transform.localPosition = Vector3.zero;
                body.color = Color.white;
                if (aim.Weapon != null) aim.Weapon.gameObject.SetActive(true); // death hides the renderer itself, so this is safe
            }
        }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }
    }

    /// <summary>The shark: bursts up with its mouth open, snaps shut, fades.</summary>
    public class SharkFx : MonoBehaviour
    {
        private Sprite bite;
        private SpriteRenderer sr;
        private float t;
        private Vector3 start;

        public void Begin(Sprite biteSprite)
        {
            bite = biteSprite;
            sr = GetComponent<SpriteRenderer>();
            start = transform.position;
            transform.localScale = Vector3.one * 0.4f;
        }

        private void Update()
        {
            t += Time.deltaTime;
            float rise = Mathf.Clamp01(t / 0.14f);
            transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.5f, 1f - (1f - rise) * (1f - rise));
            transform.position = start + new Vector3(0f, 0.35f * rise, 0f);
            if (t > 0.16f && sr.sprite != bite) sr.sprite = bite;
            if (t > 0.3f) sr.color = new Color(1f, 1f, 1f, Mathf.Clamp01(1f - (t - 0.3f) / 0.3f));
            if (t > 0.6f) Destroy(gameObject);
        }
    }
}
