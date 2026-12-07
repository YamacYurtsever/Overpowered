using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// McGregor's Secondary (right click): he lobs a dolly at the cursor, over walls. Where it lands it hits everyone
    /// around and breaks into wreckage that stays for a while. Right click again while the wreckage is there and he
    /// changes places with it in a puff of smoke: he appears at the wreckage and the wreckage where he stood, so he can
    /// swap back. The server owns the wreckage; the owner moves himself.
    /// </summary>
    public class DollyThrow : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset, ISkillIcon
    {
        [SerializeField] private Sprite dollySprite;
        [SerializeField] private Sprite wreckSprite;
        [SerializeField] private Sprite smokeSprite;
        [SerializeField] private Sprite circle;
        [SerializeField] private Sprite ring;
        [SerializeField] private float range = 8f;
        [SerializeField] private float flightTime = 0.6f;
        [SerializeField] private float radius = 1.6f;
        [SerializeField] private float damage = 20f;
        [SerializeField] private float knockback = 1.5f;
        [Tooltip("How long the wreckage stays after it lands.")]
        [SerializeField] private float wreckSeconds = 5f;
        [SerializeField] private float swapCooldown = 2f;
        [Tooltip("Starts when he throws.")]
        [SerializeField] private float cooldown = 15f;

        private const float Clearance = 0.4f;

        // xy = where the wreckage is, z = 1 while it is there
        private readonly NetworkVariable<Vector3> wreck = new NetworkVariable<Vector3>(Vector3.zero);

        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private Rigidbody2D rb;
        private float readyAt, serverReadyAt, nextSwap, serverNextSwap, serverLandAt, serverWreckEnds, localWreckEnds;
        private bool serverFlying;
        private Vector2 serverTarget;
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();

        // visuals, every machine
        private SpriteRenderer flying, flyingShadow, wreckRenderer;
        private Vector2 flyFrom, flyTo;
        private float flyStart = -10f;

        public bool HasWreck => wreck.Value.z > 0.5f;
        public float WreckTimeLeft => HasWreck ? Mathf.Max(0f, localWreckEnds - Time.time) : 0f;
        public float Range => range;
        public float Radius => radius;
        public float Damage => damage;
        public float WreckSeconds => wreckSeconds;
        public float SwapCooldown => swapCooldown;
        // While he is the tiger or the gorilla, right click is their leap, so the slot shows that instead
        public float CooldownDuration => InForm ? tattoos.LeapDuration : HasWreck ? swapCooldown : cooldown;
        public float CooldownRemaining => InForm ? tattoos.LeapRemaining : HasWreck ? Mathf.Max(0f, nextSwap - Time.time) : Mathf.Max(0f, readyAt - Time.time);
        private Tattoos tattoos;
        private bool InForm => tattoos != null && tattoos.InForm;
        public Sprite Icon => tattoos != null ? tattoos.IconFor(1) : null;

        private void Awake()
        {
            tattoos = GetComponent<Tattoos>();
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            rb = GetComponent<Rigidbody2D>();
        }

        public override void OnNetworkSpawn()
        {
            wreck.OnValueChanged += OnWreck;
            if (IsServer) health.Died += ClearWreck;
            OnWreck(Vector3.zero, wreck.Value);
        }

        public override void OnNetworkDespawn()
        {
            wreck.OnValueChanged -= OnWreck;
            if (IsServer) health.Died -= ClearWreck;
        }

        public override void OnDestroy()
        {
            if (flying != null) Destroy(flying.gameObject);
            if (flyingShadow != null) Destroy(flyingShadow.gameObject);
            if (wreckRenderer != null) Destroy(wreckRenderer.gameObject);
            base.OnDestroy();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame && !InputGate.Blocked && CanAct && !InForm)
            {
                if (HasWreck)
                {
                    if (Time.time >= nextSwap) { nextSwap = Time.time + swapCooldown; SwapRpc(); }
                }
                else if (Time.time >= readyAt && Camera.main != null)
                {
                    readyAt = Time.time + cooldown;
                    ThrowRpc((Vector2)Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue()));
                }
            }
            if (IsServer) ServerUpdate();
            AnimateFlight();
        }

        // ---------- server ----------

        [Rpc(SendTo.Server)]
        private void ThrowRpc(Vector2 target)
        {
            if (!CanAct || HasWreck || serverFlying || Time.time < serverReadyAt - 0.2f) return;
            serverReadyAt = Time.time + cooldown;
            Vector2 from = transform.position;
            Vector2 to = target - from;
            if (to.magnitude > range) target = from + to.normalized * range;
            target = FreeSpot(target); // the wreckage must be somewhere he can stand, since he can swap to it
            serverTarget = target;
            serverFlying = true;
            serverLandAt = Time.time + flightTime;
            ThrownRpc(from, target);
        }

        private void ServerUpdate()
        {
            if (serverFlying && Time.time >= serverLandAt)
            {
                serverFlying = false;
                if (health.IsDead) return;
                bool hit = false;
                hitOnce.Clear();
                overlaps.Clear();
                Physics2D.OverlapCircle(serverTarget, radius, ContactFilter2D.noFilter, overlaps);
                foreach (var col in overlaps)
                {
                    var target = col.GetComponentInParent<Health>();
                    if (target == null || target == health || target.IsDead || target.Untargetable || !hitOnce.Add(target)) continue;
                    Vector2 away = (Vector2)target.transform.position - serverTarget;
                    away = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up;
                    target.TakeDamage(damage, away, OwnerClientId);
                    target.GetComponent<Displacement>()?.Slide((Vector2)target.transform.position + away * knockback, 0.2f);
                    hit = true;
                }
                serverWreckEnds = Time.time + wreckSeconds;
                wreck.Value = new Vector3(serverTarget.x, serverTarget.y, 1f);
                LandedRpc(serverTarget, hit);
            }
            if (HasWreck && Time.time >= serverWreckEnds) ClearWreck();
        }

        [Rpc(SendTo.Server)]
        private void SwapRpc()
        {
            if (!CanAct || !HasWreck || Time.time < serverNextSwap - 0.1f) return;
            serverNextSwap = Time.time + swapCooldown;
            Vector2 me = transform.position;
            Vector2 there = wreck.Value;
            wreck.Value = new Vector3(me.x, me.y, 1f); // the wreckage takes his place
            MoveRpc(there);
            SwappedRpc(me, there);
        }

        private void ClearWreck()
        {
            if (!IsServer || !HasWreck) return;
            Vector2 at = wreck.Value;
            wreck.Value = Vector3.zero;
            GoneRpc(at);
        }

        public void ResetForMatch() { serverFlying = false; ClearWreck(); readyAt = 0f; serverReadyAt = 0f; }
        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; nextSwap = 0f; serverNextSwap = 0f; }

        /// <summary>The nearest spot around `p` inside the arena with no wall, pillar or mirror on it.</summary>
        private Vector2 FreeSpot(Vector2 p)
        {
            if (Arena.Instance != null) p = Arena.Instance.Clamp(p, Clearance);
            if (Free(p)) return p;
            for (float d = 0.25f; d <= 6f; d += 0.25f)
            {
                int steps = Mathf.Max(8, Mathf.CeilToInt(d * 12f));
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    Vector2 q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                    if (Arena.Instance != null && Arena.Instance.Clamp(q, Clearance) != q) continue;
                    if (Free(q)) return q;
                }
            }
            return p;
        }

        private bool Free(Vector2 p)
        {
            overlaps.Clear();
            Physics2D.OverlapCircle(p, Clearance, ContactFilter2D.noFilter, overlaps);
            foreach (var c in overlaps)
                if (c != null && !c.isTrigger && c.attachedRigidbody == null) return false;
            return true;
        }

        // ---------- owner: the swap moves him ----------

        [Rpc(SendTo.Owner)]
        private void MoveRpc(Vector2 to)
        {
            rb.linearVelocity = Vector2.zero;
            transform.position = to;
            rb.position = to;
            GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(to, Quaternion.identity, transform.localScale);
        }

        // ---------- every machine: what it looks like ----------

        [Rpc(SendTo.Everyone)]
        private void ThrownRpc(Vector2 from, Vector2 to)
        {
            flyFrom = from; flyTo = to; flyStart = Time.time;
            AudioManager.Play("swing", from, 0.8f, 0.75f, 0.1f);
        }

        private void AnimateFlight()
        {
            float k = (Time.time - flyStart) / flightTime;
            bool on = k >= 0f && k < 1f;
            if (flying == null && on)
            {
                flying = MakeRenderer("Dolly", dollySprite, 12);
                flyingShadow = MakeRenderer("Dolly Shadow", circle, 1, false); // a shadow, not his: no outline
                flyingShadow.color = new Color(0f, 0f, 0f, 0.3f);
            }
            if (flying == null) return;
            flying.gameObject.SetActive(on);
            flyingShadow.gameObject.SetActive(on);
            if (!on) return;
            Vector2 ground = Vector2.Lerp(flyFrom, flyTo, k);
            float height = Mathf.Sin(k * Mathf.PI) * (1.2f + Vector2.Distance(flyFrom, flyTo) * 0.15f);
            flying.transform.position = ground + Vector2.up * height;
            flying.transform.rotation = Quaternion.Euler(0f, 0f, -k * 540f * Mathf.Sign(flyTo.x - flyFrom.x + 0.001f));
            flying.transform.localScale = Vector3.one * (1f + 0.25f * Mathf.Sin(k * Mathf.PI));
            flyingShadow.transform.position = ground;
            flyingShadow.transform.localScale = Vector3.one * Mathf.Lerp(0.5f, 0.9f, k);
        }

        private SpriteRenderer MakeRenderer(string name, Sprite sprite, int order, bool outlined = true)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            if (outlined) SpriteOutline.Add(sr, NetPlayer.ColorOf(OwnerClientId), true, 0.03f); // whose dolly it is, with several McGregors
            return sr;
        }

        private void OnWreck(Vector3 was, Vector3 now)
        {
            bool on = now.z > 0.5f;
            if (on && was.z <= 0.5f) localWreckEnds = Time.time + wreckSeconds;
            if (wreckRenderer == null && on) wreckRenderer = MakeRenderer("Dolly Wreck", wreckSprite, 3);
            if (wreckRenderer == null) return;
            wreckRenderer.gameObject.SetActive(on);
            if (on) wreckRenderer.transform.position = new Vector2(now.x, now.y);
        }

        [Rpc(SendTo.Everyone)]
        private void LandedRpc(Vector2 at, bool hit)
        {
            AudioManager.Play("club_hit", at, 1f, 0.7f, 0.05f);
            AudioManager.Play("stun", at, 0.5f, 1.4f, 0.1f);
            if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(hit ? 0.25f : 0.12f);
            Fx(ring, at, new Color(1f, 0.85f, 0.6f, 0.8f), radius * 0.6f, radius * 2.2f, 0.3f, 9);
            Smoke(at, 6, 0.8f);
        }

        [Rpc(SendTo.Everyone)]
        private void SwappedRpc(Vector2 from, Vector2 to)
        {
            Smoke(from, 9, 1f);
            Smoke(to, 9, 1f);
            AudioManager.Play("swing", from, 0.6f, 0.55f, 0.1f);
            AudioManager.Play("swing", to, 0.8f, 0.65f, 0.1f);
        }

        [Rpc(SendTo.Everyone)]
        private void GoneRpc(Vector2 at) => Smoke(at, 4, 0.6f);

        // A cloud of smoke: puffs that swell, drift outward and up, and fade
        private void Smoke(Vector2 at, int count, float size)
        {
            if (smokeSprite == null) return;
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.Range(-0.4f, 0.4f)) * Mathf.PI * 2f / count;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var go = Fx(smokeSprite, at + dir * 0.15f, new Color(1f, 1f, 1f, 0.9f), size * Random.Range(1.6f, 2.2f), size * Random.Range(3f, 4f), Random.Range(0.45f, 0.75f), 13);
                go.AddComponent<SmokeDrift>().Begin(dir * Random.Range(1.2f, 2.2f) + Vector2.up * 0.6f);
            }
        }

        private static GameObject Fx(Sprite sprite, Vector2 at, Color color, float from, float to, float seconds, int order)
        {
            var go = new GameObject("Dolly Fx", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            go.AddComponent<FadeAway>().Begin(from, to, seconds);
            return go;
        }
    }

    /// <summary>Moves a smoke puff along a velocity that slows down.</summary>
    public class SmokeDrift : MonoBehaviour
    {
        private Vector2 velocity;
        public void Begin(Vector2 v) => velocity = v;

        private void Update()
        {
            transform.position += (Vector3)(velocity * Time.deltaTime);
            velocity = Vector2.Lerp(velocity, Vector2.zero, 4f * Time.deltaTime);
        }
    }
}
