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
        [SerializeField] private Sprite runeSprite;
        [SerializeField] private float cooldown = 8f;
        [SerializeField] private float castRange = 8f;
        [SerializeField] private float radius = 1.5f;
        [SerializeField] private float chargeTime = 0.7f;
        [SerializeField] private float damage = 35f;
        [SerializeField] private float stunSeconds = 1.4f;

        private Sprite[] Flames => burn != null ? burn.Frames : null;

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

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (split == null || !split.Splitting);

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
            go.GetComponent<FireZoneMarker>().Begin(runeSprite, circle, Flames, radius, blastAt);
            AudioManager.Play("fire", at, 0.5f, 0.8f, 0.05f);
        }

        // A white-hot flash, a shockwave, a burst of purple flames across the circle, and a scorch left behind
        [Rpc(SendTo.Everyone)]
        private void BlastedRpc(Vector2 at, bool hit)
        {
            float d = radius * 2f;
            if (runeSprite != null) FxPop.Spawn(at, new[] { runeSprite }, new Color(0.35f, 0.15f, 0.5f, 0.5f), -5, d / 3f, d / 3f, 1.2f); // the rune, burnt into the ground for a moment
            FxPop.Spawn(at, new[] { circle }, new Color(0.95f, 0.85f, 1f, 0.9f), 8, d * 0.85f, d * 1.05f, 0.16f);     // flash
            FxPop.Spawn(at, new[] { ring }, new Color(0.8f, 0.55f, 1f, 0.95f), 9, d, d * 1.7f, 0.35f);                // shockwave
            if (runeSprite != null) FxPop.Spawn(at, new[] { runeSprite }, new Color(1f, 0.9f, 1f, 1f), 9, d / 3f, d / 3f * 1.25f, 0.3f);
            var flames = Flames;
            if (flames != null)
                for (int i = 0; i < 14; i++)
                {
                    Vector2 p = at + Random.insideUnitCircle * radius * 0.85f;
                    float s = Random.Range(0.6f, 1f) * (radius / 1.5f);
                    FxPop.Spawn(p, flames, Color.white, 12, s * 0.5f, s * 1.3f, Random.Range(0.35f, 0.55f), Random.Range(0f, 0.12f), new Vector2(0f, Random.Range(0.3f, 0.6f)));
                }
            AudioManager.Play("explosion", at, 0.65f, 1.2f, 0.08f);
            AudioManager.Play("fire", at, 0.5f, 1.1f, 0.1f);
            if (CameraRig.Instance != null && NetPlayer.Local != null && ((Vector2)NetPlayer.Local.transform.position - at).sqrMagnitude < 36f)
                CameraRig.Instance.Shake(hit && IsOwner ? 0.2f : 0.1f);
        }

        // ---------- cooldowns per half ----------

        public void ResetCooldown() { readyAt = otherReadyAt = serverReadyAt = serverOtherReadyAt = 0f; }
        public void ReadyOtherHalf() { otherReadyAt = 0f; serverOtherReadyAt = 0f; }
        public void SwapOwnerHalves() => (readyAt, otherReadyAt) = (otherReadyAt, readyAt);
        public void SwapServerHalves() => (serverReadyAt, serverOtherReadyAt) = (serverOtherReadyAt, serverReadyAt);
    }
}
