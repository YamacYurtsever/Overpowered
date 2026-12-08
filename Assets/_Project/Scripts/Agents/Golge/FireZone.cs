using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Gölge's Secondary (right click): marks a circle at the cursor. After a short charge-up it blasts everyone inside
    /// for area damage and sets them on fire; anyone who was already burning is also stunned. The zone stays where it was
    /// cast, whichever half he plays by then. Each half has its own cooldown.
    /// </summary>
    public class FireZone : NetworkBehaviour, ISkillCooldown, IResetCooldown, IHalfCooldown
    {
        [SerializeField] private Sprite circle;
        [SerializeField] private Sprite ring;
        [SerializeField] private float cooldown = 9f;
        [SerializeField] private float castRange = 8f;
        [SerializeField] private float radius = 2f;
        [SerializeField] private float chargeTime = 0.8f;
        [SerializeField] private float damage = 25f;
        [SerializeField] private float stunSeconds = 1f;

        private static readonly Color Purple = new Color(0.7f, 0.4f, 1f);

        private Health health;
        private StatusEffects status;
        private GolgeBurn burn;
        private Split split;
        private float readyAt, otherReadyAt, serverReadyAt, serverOtherReadyAt;
        private readonly List<(Vector2 at, double blastAt)> pending = new List<(Vector2, double)>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();

        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);
        public float CastRange => castRange;
        public float Radius => radius;
        public float ChargeTime => chargeTime;
        public float Damage => damage;
        public float StunSeconds => stunSeconds;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            burn = GetComponent<GolgeBurn>();
            split = GetComponent<Split>();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (IsOwner && IsSpawned && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame
                && Time.time >= readyAt && CanAct && !InputGate.Blocked && Camera.main != null)
            {
                readyAt = Time.time + cooldown;
                CastRpc(Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue()));
            }
            if (IsServer) ServerBlasts();
        }

        [Rpc(SendTo.Server)]
        private void CastRpc(Vector2 target)
        {
            if (!CanAct || Time.time < serverReadyAt - 0.2f) return;
            serverReadyAt = Time.time + cooldown;
            Vector2 from = transform.position;
            Vector2 at = from + Vector2.ClampMagnitude(target - from, castRange);
            if (Arena.Instance != null) at = Arena.Instance.Clamp(at, 0.3f);
            double blastAt = NetworkManager.ServerTime.Time + chargeTime;
            pending.Add((at, blastAt));
            CastedRpc(at, blastAt);
        }

        // Server: blast each zone whose charge-up is over
        private void ServerBlasts()
        {
            double now = NetworkManager.ServerTime.Time;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (now < pending[i].blastAt) continue;
                Vector2 at = pending[i].at;
                pending.RemoveAt(i);
                Blast(at);
            }
        }

        private void Blast(Vector2 at)
        {
            var other = split != null ? split.OtherHalfHealth : null;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(at, radius, ContactFilter2D.noFilter, overlaps);
            bool hit = false;
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target == other || target.IsDead || target.Untargetable || !hitOnce.Add(target)) continue;
                bool wasBurning = GolgeBurn.IsBurning(target);
                Vector2 away = (Vector2)target.transform.position - at;
                target.TakeDamage(damage, away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.down, OwnerClientId);
                if (wasBurning) target.GetComponent<StatusEffects>()?.Stun(stunSeconds);
                if (burn != null) burn.Ignite(target);
                hit = true;
            }
            BlastedRpc(at, hit);
        }

        // ---------- what everyone sees ----------

        [Rpc(SendTo.Everyone)]
        private void CastedRpc(Vector2 at, double blastAt)
        {
            var go = new GameObject("Fire Zone", typeof(FireZoneMarker));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at;
            go.GetComponent<FireZoneMarker>().Begin(circle, ring, radius, blastAt, Purple);
            AudioManager.Play("warning", at, 0.5f, 1.3f, 0.05f);
        }

        [Rpc(SendTo.Everyone)]
        private void BlastedRpc(Vector2 at, bool hit)
        {
            var go = new GameObject("Fire Zone Blast", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = circle;
            sr.color = new Color(Purple.r, Purple.g, Purple.b, 0.7f);
            sr.sortingOrder = 8;
            go.AddComponent<FadeAway>().Begin(radius * 2f, radius * 2.4f, 0.3f);
            var r = new GameObject("Fire Zone Ring", typeof(SpriteRenderer));
            r.transform.SetParent(SceneContainers.Fx, false);
            r.transform.position = at;
            var rr = r.GetComponent<SpriteRenderer>();
            rr.sprite = ring;
            rr.color = new Color(0.9f, 0.7f, 1f, 0.9f);
            rr.sortingOrder = 9;
            r.AddComponent<FadeAway>().Begin(radius * 2f, radius * 3f, 0.35f);
            AudioManager.Play("explosion", at, 0.6f, 1.25f, 0.08f);
            if (hit && IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(0.15f);
        }

        // ---------- cooldowns per half ----------

        public void ResetCooldown() { readyAt = otherReadyAt = serverReadyAt = serverOtherReadyAt = 0f; }
        public void CopyToOtherHalf() { otherReadyAt = readyAt; serverOtherReadyAt = serverReadyAt; }
        public void SwapOwnerHalves() => (readyAt, otherReadyAt) = (otherReadyAt, readyAt);
        public void SwapServerHalves() => (serverReadyAt, serverOtherReadyAt) = (serverOtherReadyAt, serverReadyAt);
    }
}
