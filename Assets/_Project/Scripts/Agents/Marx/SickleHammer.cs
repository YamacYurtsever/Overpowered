using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Marx's Primary (left click, hold): his attacks alternate between the sickle and the hammer, so every pull is
    /// followed by a push. Both are melee arcs checked on the server the moment he swings, like Arda's swing.
    /// Sickle: a thrust straight forward and back that damages everyone along it and drags them all to just in front
    /// of him (it does not reach through walls). Hammer: an arc that damages and knocks them away.
    /// Passive, momentum: each attack that hits gives a stack, each stack makes him attack faster (up to a cap); after a
    /// short pause without a hit the stacks fade one at a time. The weapon in his hand is the one that comes next, and it
    /// also decides which tile his Secondary lays (sickle: crop fields, hammer: train tracks).
    /// </summary>
    public class SickleHammer : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset
    {
        [SerializeField] private Sprite sickleSprite;
        [SerializeField] private Sprite hammerSprite;
        [SerializeField] private Sprite swooshSprite;
        [Tooltip("Seconds between attacks with no momentum.")]
        [SerializeField] private float baseCooldown = 0.5f;
        [SerializeField] private float arc = 100f;
        [Header("Sickle (a thrust forward and back)")]
        [SerializeField] private float sickleReach = 3.2f;
        [Tooltip("Half the width of the thrust: anyone this close to its line is caught.")]
        [SerializeField] private float sickleHalfWidth = 0.55f;
        [SerializeField] private float sickleDamage = 8f;
        [Tooltip("Where the pull leaves them: this far in front of him.")]
        [SerializeField] private float pullTo = 0.8f;
        [Header("Hammer")]
        [SerializeField] private float hammerReach = 1.6f;
        [SerializeField] private float hammerDamage = 11f;
        [SerializeField] private float pushDistance = 1.5f;
        [Header("Momentum")]
        [SerializeField] private float speedPerStack = 0.08f;
        [SerializeField] private int maxStacks = 8;
        [SerializeField] private float fadeDelay = 2.5f;
        [SerializeField] private float fadePeriod = 0.4f;

        private const float SwingTime = 0.13f;
        private const float ThrustTime = 0.24f;

        private readonly NetworkVariable<bool> hammerNext = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<byte> momentum = new NetworkVariable<byte>(0);
        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private float nextSwing, serverNextSwing, serverLastHit, serverNextFade;
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();
        private float swingStart = -10f, swingHalf;
        private bool lastWasHammer;
        private bool shownHammer;

        /// <summary>True when the next attack is the hammer (so the Secondary lays tracks).</summary>
        public bool HammerNext => hammerNext.Value;
        public int Momentum => momentum.Value;
        public int MaxStacks => maxStacks;
        public float CooldownDuration => baseCooldown / (1f + speedPerStack * momentum.Value);
        public float CooldownRemaining => Mathf.Max(0f, nextSwing - Time.time);
        public float BaseCooldown => baseCooldown;
        public float FastestCooldown => baseCooldown / (1f + speedPerStack * maxStacks);
        public float Arc => arc;
        public float SickleReach => sickleReach;
        public float SickleDamage => sickleDamage;
        public float PullTo => pullTo;
        public float SickleHalfWidth => sickleHalfWidth;
        public float HammerReach => hammerReach;
        public float HammerDamage => hammerDamage;
        public float PushDistance => pushDistance;
        public float SpeedPerStack => speedPerStack;
        public float FadeDelay => fadeDelay;
        public float FadePeriod => fadePeriod;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner) OwnerInput();
            if (IsServer) FadeMomentum();
        }

        private void OwnerInput()
        {
            var m = Mouse.current;
            bool held = m != null && m.leftButton.isPressed && !InputGate.Blocked && CanAct;
            if (!held || Time.time < nextSwing) return;
            nextSwing = Time.time + CooldownDuration;
            AttackRpc(aim.AimDirection);
        }

        // ---------- server ----------

        [Rpc(SendTo.Server)]
        private void AttackRpc(Vector2 dir)
        {
            if (!CanAct || Time.time < serverNextSwing - 0.08f) return;
            serverNextSwing = Time.time + CooldownDuration;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            bool hammer = hammerNext.Value;
            bool hit = Strike(aim.OrbitCenter, dir, hammer);
            bool terrain = hammer && StrikeTerrain(aim.OrbitCenter, dir); // walls and mountains: no momentum for these
            hammerNext.Value = !hammer; // even a swing at nothing switches the weapon
            if (hit)
            {
                if (momentum.Value < maxStacks) momentum.Value++;
                serverLastHit = Time.time;
                serverNextFade = Time.time + fadeDelay;
            }
            SwungRpc(dir, hammer, hit, terrain);
        }

        private void FadeMomentum()
        {
            if (momentum.Value == 0 || Time.time < serverNextFade) return;
            momentum.Value--;
            serverNextFade = Time.time + fadePeriod;
        }

        /// <summary>Server: the hammer hurts everyone in its arc and knocks them away; the sickle hurts everyone along its
        /// thrust and drags them all in.</summary>
        private bool Strike(Vector2 center, Vector2 facing, bool hammer)
        {
            float range = hammer ? hammerReach : sickleReach;
            bool hit = false;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(center, range + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || target.Untargetable || !hitOnce.Add(target)) continue;
                Vector2 pos = target.transform.position;
                Vector2 to = pos - center;
                if (hammer)
                {
                    if (to.sqrMagnitude > (range + 0.35f) * (range + 0.35f)) continue;
                    if (to.sqrMagnitude >= 0.09f && Vector2.Angle(facing, to) > arc * 0.5f) continue;
                }
                else
                {
                    float along = Vector2.Dot(to, facing);
                    float side = Mathf.Abs(to.x * facing.y - to.y * facing.x);
                    if (along < -0.3f || along > range + 0.35f || side > sickleHalfWidth + 0.35f) continue;
                    if (WallBetween(center, pos)) continue;
                }
                Vector2 away = to.sqrMagnitude > 0.0001f ? to.normalized : facing;

                // Damage first (it knocks a rider off the cart), then the slide
                target.TakeDamage(hammer ? hammerDamage : sickleDamage, hammer ? away : -facing, OwnerClientId);
                hit = true;
                if (target.IsDead) continue;
                var slide = target.GetComponent<Displacement>();
                if (slide == null) continue;
                if (hammer) slide.Slide(pos + away * pushDistance, 0.18f);
                else slide.Slide(center + facing * pullTo, ThrustTime * 0.6f); // in with the sickle as it comes back
            }
            return hit;
        }

        private readonly HashSet<Object> terrainOnce = new HashSet<Object>();

        /// <summary>Server: the hammer also hits inner wall blocks and standing mountains in its arc (enough hits break them).</summary>
        private bool StrikeTerrain(Vector2 center, Vector2 facing)
        {
            bool any = false;
            terrainOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(center, hammerReach + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                if (col == null || !col.enabled) continue;
                var block = col.GetComponent<WallBlock>();
                var mountain = block == null ? col.GetComponent<Mountain>() : null;
                if (block == null && (mountain == null || !mountain.Standing)) continue;
                if (!terrainOnce.Add(block != null ? (Object)block : mountain)) continue;

                Vector2 to = col.ClosestPoint(center) - center;
                if (to.sqrMagnitude > hammerReach * hammerReach) continue;
                if (to.sqrMagnitude >= 0.09f && Vector2.Angle(facing, to) > arc * 0.5f) continue;
                if (block != null) { if (BreakableWalls.Instance != null && BreakableWalls.Instance.Hit(block.Cell)) any = true; }
                else { mountain.ServerHit(); any = true; }
            }
            return any;
        }

        private readonly RaycastHit2D[] wallHits = new RaycastHit2D[8];

        // A wall or a standing mountain between him and the target (players and dummies have bodies, walls do not)
        private bool WallBetween(Vector2 from, Vector2 to)
        {
            int n = Physics2D.Linecast(from, to, ContactFilter2D.noFilter, wallHits);
            for (int i = 0; i < n; i++)
                if (!wallHits[i].collider.isTrigger && wallHits[i].collider.attachedRigidbody == null) return true;
            return false;
        }

        public void ResetForMatch()
        {
            momentum.Value = 0;
            hammerNext.Value = false;
            serverNextSwing = 0f;
            ResetCooldownRpc();
        }

        [Rpc(SendTo.Owner)]
        private void ResetCooldownRpc() => nextSwing = 0f;

        // ---------- every machine: what it looks and sounds like ----------

        [Rpc(SendTo.Everyone)]
        private void SwungRpc(Vector2 dir, bool hammer, bool hit, bool terrain)
        {
            if (!IsOwner) aim.SetRemoteAim(dir);
            swingStart = Time.time;
            swingHalf = arc * 0.5f;
            lastWasHammer = hammer;
            if (hammer) Swoosh(dir, hammerReach); // the sickle's thrust is the weapon itself flying out and back
            AudioManager.Play(hammer ? "hammer" : "sickle", transform.position, hammer ? 0.8f : 0.7f, 1f, 0.1f);
            if (IsOwner && (hit || terrain) && CameraRig.Instance != null) CameraRig.Instance.Shake(hammer ? 0.14f : 0.08f);
        }

        private void Swoosh(Vector2 dir, float range)
        {
            if (swooshSprite == null) return;
            // Not under him: a swing stays visible even when he is hidden in a bush
            var go = new GameObject("Swoosh", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = aim.OrbitCenter;
            go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = swooshSprite;
            sr.color = new Color(1f, 0.72f, 0.6f, 0.85f);
            sr.sortingOrder = 12;
            float size = range * 2f / Mathf.Max(0.01f, swooshSprite.bounds.size.x * (23.5f / 24f));
            go.AddComponent<FadeAway>().Begin(size, size * 1.06f, 0.16f);
        }

        // The weapon in his hand is the next one, except while the last one is still moving. The hammer sweeps across
        // its arc; the sickle flies straight out to its reach and back.
        private void LateUpdate()
        {
            if (!IsSpawned || aim.Weapon == null || health.IsDead) return;
            float since = Time.time - swingStart;
            bool moving = lastWasHammer ? since <= SwingTime * 1.6f : since <= ThrustTime;
            bool showHammer = moving ? lastWasHammer : hammerNext.Value;
            if (aim.WeaponRenderer != null && shownHammer != showHammer)
            {
                shownHammer = showHammer;
                aim.WeaponRenderer.sprite = shownHammer ? hammerSprite : sickleSprite;
            }
            if (!moving || since < 0f) return;

            Vector2 center = aim.OrbitCenter;
            float dist = Vector2.Distance(aim.Weapon.position, center);
            float baseAngle = Mathf.Atan2(aim.AimDirection.y, aim.AimDirection.x) * Mathf.Rad2Deg;
            if (!lastWasHammer)
            {
                float k = since / ThrustTime;
                float outward = k < 0.45f ? 1f - (1f - k / 0.45f) * (1f - k / 0.45f) : 1f - (k - 0.45f) / 0.55f; // fast out, back in
                aim.Weapon.position = center + aim.AimDirection * Mathf.Lerp(dist, sickleReach, Mathf.Clamp01(outward));
                return;
            }
            float t = Mathf.Clamp01(since / SwingTime);
            float side = aim.AimDirection.x < 0f ? -1f : 1f;
            float angle = baseAngle + side * Mathf.Lerp(swingHalf, -swingHalf, 1f - (1f - t) * (1f - t));
            float rad = angle * Mathf.Deg2Rad;
            aim.Weapon.position = center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * dist;
            aim.Weapon.rotation = Quaternion.Euler(0f, 0f, angle);
        }

        public void ResetCooldown() { nextSwing = 0f; serverNextSwing = 0f; }
    }
}
