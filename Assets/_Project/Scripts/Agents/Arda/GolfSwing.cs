using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Arda's Primary (left click, hold): fast golf swings in an arc toward the mouse. Melee: the server checks who is
    /// in the arc the moment he swings.
    /// With the driver (Special) the swing is bigger, it knocks projectiles in the arc back (cards, bubbles, verses, fireballs: they
    /// fly off along the swing, keep their damage and now hurt for Arda), and holding the button spins him in place,
    /// hitting all around.
    /// </summary>
    public class GolfSwing : NetworkBehaviour, ISkillCooldown, IResetCooldown, ISkillAvailable
    {
        [SerializeField] private Sprite swooshSprite;
        [SerializeField] private Sprite ringSprite;
        [SerializeField] private float cooldown = 0.35f;
        [SerializeField] private float arc = 100f;
        [Tooltip("Short on purpose: the swing has no wall check, so it must not reach the far side of a wall.")]
        [SerializeField] private float reach = 1.6f;
        [SerializeField] private float damage = 9f;
        [Header("With the driver")]
        [SerializeField] private float driverArc = 140f;
        [SerializeField] private float driverReach = 2.6f;
        [SerializeField] private float driverDamage = 20f;
        [Header("Driver spin (hold Primary)")]
        [SerializeField] private float spinPeriod = 0.4f;
        [SerializeField] private float spinDamage = 12f;
        [SerializeField] private float spinSpeedFactor = 0.7f;

        private const float SwingTime = 0.13f;

        private readonly NetworkVariable<bool> spinning = new NetworkVariable<bool>(false);
        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private PlayerController move;
        private ScubaDive dive;
        private DriverClub driver;
        private float nextSwing, serverNextSwing, serverNextTurn, heldSince;
        private bool wasHeld, wantSpin;
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();

        // the swing animation, on every machine
        private float swingStart = -10f, swingHalf;
        private float spinAngle;

        public bool Spinning => spinning.Value;
        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, nextSwing - Time.time);
        public bool Available => dive == null || !dive.Diving;
        public float Arc => arc;
        public float Reach => reach;
        public float Damage => damage;
        public float DriverArc => driverArc;
        public float DriverReach => driverReach;
        public float DriverDamage => driverDamage;
        public float SpinPeriod => spinPeriod;
        public float SpinDamage => spinDamage;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            move = GetComponent<PlayerController>();
            dive = GetComponent<ScubaDive>();
            driver = GetComponent<DriverClub>();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (dive == null || !dive.Diving);
        private bool DriverOn => driver != null && driver.Active;

        private void Update()
        {
            if (IsOwner && IsSpawned) OwnerInput();
            if (IsServer && IsSpawned) ServerSpin();
        }

        // ---------- owner: swing, or spin while the driver is out ----------

        private void OwnerInput()
        {
            var m = Mouse.current;
            bool held = m != null && m.leftButton.isPressed && !InputGate.Blocked && CanAct;
            if (held && !wasHeld) heldSince = Time.time;
            wasHeld = held;

            bool want = held && DriverOn && Time.time - heldSince >= cooldown; // keep holding after a driver swing and he spins
            if (want != wantSpin) { wantSpin = want; SpinRpc(want); }
            move.SpeedMultiplier = (spinning.Value ? spinSpeedFactor : 1f) * (dive != null ? dive.SpeedFactor : 1f);

            if (held && !wantSpin && !spinning.Value && Time.time >= nextSwing)
            {
                nextSwing = Time.time + cooldown;
                SwingRpc(aim.AimDirection);
            }
        }

        [Rpc(SendTo.Server)]
        private void SwingRpc(Vector2 dir)
        {
            if (!CanAct || spinning.Value || Time.time < serverNextSwing - 0.08f) return;
            serverNextSwing = Time.time + cooldown;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            bool big = DriverOn;
            bool hit = Strike(aim.OrbitCenter, dir, big ? driverArc : arc, big ? driverReach : reach, big ? driverDamage : damage, out bool deflected);
            SwungRpc(dir, big, hit, deflected);
        }

        [Rpc(SendTo.Server)]
        private void SpinRpc(bool on)
        {
            if (on && (!CanAct || !DriverOn)) return;
            if (on && !spinning.Value) serverNextTurn = Time.time;
            spinning.Value = on;
        }

        // ---------- server ----------

        private void ServerSpin()
        {
            if (!spinning.Value) return;
            if (!CanAct || !DriverOn) { spinning.Value = false; return; } // a stun, a dive or the driver running out ends it
            if (Time.time < serverNextTurn) return;
            serverNextTurn = Time.time + spinPeriod;
            bool hit = Strike(aim.OrbitCenter, Vector2.right, 360f, driverReach, spinDamage, out bool deflected);
            TurnedRpc(hit, deflected);
        }

        /// <summary>Server: hurt everyone in the arc and, with the driver out, knock back the projectiles in it.</summary>
        private bool Strike(Vector2 center, Vector2 facing, float arcDeg, float range, float dmg, out bool deflected)
        {
            bool InArc(Vector2 p, float extra)
            {
                Vector2 to = p - center;
                if (to.sqrMagnitude > (range + extra) * (range + extra)) return false;
                return arcDeg >= 360f || to.sqrMagnitude < 0.09f || Vector2.Angle(facing, to) <= arcDeg * 0.5f;
            }
            Vector2 Out(Vector2 p)
            {
                Vector2 radial = p - center;
                radial = radial.sqrMagnitude > 0.0001f ? radial.normalized : facing;
                return arcDeg >= 360f ? radial : (facing + radial * 0.5f).normalized; // along the swing, fanned a little
            }

            bool hit = false;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(center, range, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || target.Untargetable || !hitOnce.Add(target)) continue;
                if (!InArc(target.transform.position, 0.35f)) continue;
                Vector2 to = (Vector2)target.transform.position - center;
                target.TakeDamage(dmg, to.sqrMagnitude > 0.0001f ? to.normalized : facing, OwnerClientId);
                hit = true;
            }

            deflected = false;
            if (!DriverOn) return hit; // only the driver knocks shots back

            ulong me = OwnerClientId;
            int n = 0;
            foreach (var kit in BubbleKit.All) n += kit.DeflectWhere(InArc, Out, me);
            foreach (var kit in VerseKit.All) n += kit.DeflectWhere(InArc, Out, me);
            foreach (var kit in Fireballs.All) n += kit.DeflectWhere(InArc, Out, me);
            foreach (var kit in DummyShooter.All) n += kit.DeflectWhere(InArc, Out, me); // the training dummies' shots
            foreach (var card in ThrownCard.Flying())
            {
                if (card.HitterId == me || !InArc(card.Position, 0.2f)) continue;
                DeflectCardRpc(card.Id, card.Position, Out(card.Position));
                n++;
            }
            deflected = n > 0;
            return hit;
        }

        [Rpc(SendTo.Everyone)]
        private void DeflectCardRpc(uint id, Vector2 pos, Vector2 dir) => ThrownCard.Deflect(id, pos, dir, transform);

        // ---------- every machine: what it looks and sounds like ----------

        [Rpc(SendTo.Everyone)]
        private void SwungRpc(Vector2 dir, bool big, bool hit, bool deflected)
        {
            if (!IsOwner) aim.SetRemoteAim(dir);
            swingStart = Time.time;
            swingHalf = (big ? driverArc : arc) * 0.5f;
            Swoosh(dir, big ? driverReach : reach, big);
            AudioManager.Play("swing", transform.position, big ? 0.9f : 0.6f, big ? 0.8f : 1.05f, 0.1f);
            Feedback(hit, deflected, big);
        }

        [Rpc(SendTo.Everyone)]
        private void TurnedRpc(bool hit, bool deflected)
        {
            var go = new GameObject("Spin", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = aim.OrbitCenter;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = ringSprite;
            sr.color = new Color(1f, 0.92f, 0.6f, 0.55f);
            sr.sortingOrder = 9;
            go.AddComponent<FadeAway>().Begin(driverReach * 1.6f, driverReach * 2.1f, 0.25f);
            AudioManager.Play("swing", transform.position, 0.7f, 0.75f, 0.1f);
            Feedback(hit, deflected, true);
        }

        private void Feedback(bool hit, bool deflected, bool big)
        {
            if (hit) AudioManager.Play("club_hit", transform.position, big ? 1f : 0.8f, big ? 0.8f : 1f, 0.1f);
            if (deflected) AudioManager.Play("deflect", transform.position, 0.9f, 1f, 0.1f);
            if (IsOwner && (hit || deflected) && CameraRig.Instance != null) CameraRig.Instance.Shake(big ? 0.2f : 0.1f);
        }

        private void Swoosh(Vector2 dir, float range, bool big)
        {
            var go = new GameObject("Swoosh", typeof(SpriteRenderer), typeof(ConcealIgnore)); // a swing gives away someone hidden in a bush
            go.transform.SetParent(transform, false); // follows him for its short life
            go.transform.position = aim.OrbitCenter;
            go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = swooshSprite;
            sr.color = big ? new Color(1f, 0.88f, 0.5f, 0.9f) : new Color(1f, 1f, 1f, 0.75f);
            sr.sortingOrder = 12;
            float size = range * 2f / Mathf.Max(0.01f, swooshSprite.bounds.size.x * (23.5f / 24f));
            go.AddComponent<FadeAway>().Begin(size, size * 1.06f, 0.16f);
        }

        // The club sweeps across the arc, or whirls around him while spinning (after PlayerAim has placed it)
        private void LateUpdate()
        {
            if (!IsSpawned || aim.Weapon == null || health.IsDead) return;
            Vector2 center = aim.OrbitCenter;
            float dist = Vector2.Distance(aim.Weapon.position, center);
            float baseAngle = Mathf.Atan2(aim.AimDirection.y, aim.AimDirection.x) * Mathf.Rad2Deg;
            float angle;
            if (spinning.Value)
            {
                spinAngle -= 360f / spinPeriod * Time.deltaTime;
                angle = spinAngle;
            }
            else
            {
                spinAngle = baseAngle;
                float t = (Time.time - swingStart) / SwingTime;
                if (t < 0f || t > 1.6f) return;
                float side = aim.AimDirection.x < 0f ? -1f : 1f; // over the top, then down
                angle = baseAngle + side * Mathf.Lerp(swingHalf, -swingHalf, 1f - (1f - Mathf.Clamp01(t)) * (1f - Mathf.Clamp01(t)));
            }
            float rad = angle * Mathf.Deg2Rad;
            aim.Weapon.position = center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * dist;
            aim.Weapon.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        public override void OnNetworkDespawn() { if (IsOwner && move != null) move.SpeedMultiplier = 1f; }

        public void ResetCooldown() { nextSwing = 0f; serverNextSwing = 0f; }
    }
}
