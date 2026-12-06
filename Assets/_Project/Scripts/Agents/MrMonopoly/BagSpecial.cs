using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Special (space): lob the whole bag at the cursor. It explodes where it lands and scatters money.
    /// Blast radius and damage grow with the money in the bag (square root, uncapped). Afterwards he has no bag
    /// until he walks over it or its timer runs out, then it comes back with the same cards it had when thrown.
    /// The bagless time is the Special's cooldown, so it cannot be chained.
    /// </summary>
    [RequireComponent(typeof(Bag), typeof(PlayerAim))]
    public class BagSpecial : MonoBehaviour, ISkillCooldown
    {
        [Header("Throw")]
        [SerializeField] private float minRange = 1.5f;
        [SerializeField] private float maxRange = 9f;
        [SerializeField] private float throwSpeed = 14f;
        [Tooltip("The bag always lands this far clear of walls and the arena edge, so it can be walked over again.")]
        [SerializeField] private float landingClearance = 0.6f;

        [Header("Blast (grows with the square root of the bag's money)")]
        [SerializeField] private float radiusScale = 0.12f;
        [SerializeField] private float damageScale = 5f;
        [Range(0f, 1f)] [SerializeField] private float edgeDamage = 0.5f;
        [SerializeField] private float shake = 0.35f;

        [Header("Bagless")]
        [SerializeField] private float returnTime = 6f;

        [Header("Assets")]
        [SerializeField] private ThrownBag thrownBagPrefab;
        [SerializeField] private DroppedBag droppedBagPrefab;
        [SerializeField] private CardSet cardSet;
        [SerializeField] private Sprite circle;
        [SerializeField] private Sprite ring;

        private PlayerAim aim;
        private StatusEffects status;
        private Health health;
        private DroppedBag dropped;
        private int[] carried = new int[0]; // what the bag held when it was thrown
        private bool inFlight;
        private float returnAt;

        public Bag Bag { get; private set; }

        // The bagless time is this skill's cooldown.
        public float CooldownDuration => returnTime;
        public float CooldownRemaining => Bag.HasBag ? 0f : inFlight ? returnTime : Mathf.Max(0f, returnAt - Time.time);

        public float RadiusFor(int money) => radiusScale * Mathf.Sqrt(money);
        public float DamageFor(int money) => damageScale * Mathf.Sqrt(money);

        private void Awake()
        {
            Bag = GetComponent<Bag>();
            aim = GetComponent<PlayerAim>();
            status = GetComponent<StatusEffects>();
            health = GetComponent<Health>();
        }

        private void Update()
        {
            if (!Bag.HasBag && !inFlight && Time.time >= returnAt) ReturnBag();

            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) TryThrow();
        }

        public bool TryThrow()
        {
            if (!Bag.HasBag || inFlight || Bag.Money <= 0) return false;
            if (status != null && status.IsStunned) return false;
            if (Camera.main == null || Mouse.current == null) return false;

            Vector2 from = aim.WeaponPosition;
            Vector2 mouse = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            Vector2 to = from + Vector2.ClampMagnitude(mouse - from, maxRange);
            if ((to - from).magnitude < minRange) to = from + aim.AimDirection * minRange;
            to = FindReachable(to); // it may fly over walls, but it never lands where it cannot be picked up again

            int money = Bag.Money;
            float visualScale = aim.WeaponScale;
            carried = Bag.TakeAll();
            if (aim.WeaponRenderer != null) aim.WeaponRenderer.enabled = false;

            var bag = Instantiate(thrownBagPrefab, from, Quaternion.identity, SceneContainers.Projectiles);
            bag.Launch(this, money, from, to, throwSpeed, visualScale);
            inFlight = true;
            return true;
        }

        /// <summary>
        /// Moves a landing point to the nearest spot the owner can walk to: inside the arena and not inside a wall.
        /// The bag still flies over walls, but it lands beside them.
        /// </summary>
        public Vector2 FindReachable(Vector2 point)
        {
            var arena = Arena.Instance;
            if (arena != null) point = arena.Clamp(point, landingClearance);

            for (int attempt = 0; attempt < 6; attempt++)
            {
                bool moved = false;
                foreach (var col in Physics2D.OverlapCircleAll(point, landingClearance))
                {
                    if (col.isTrigger || col.attachedRigidbody != null) continue; // only static, solid things (walls)
                    point = PushOut(point, col.bounds, landingClearance);
                    moved = true;
                    break;
                }
                if (arena != null) point = arena.Clamp(point, landingClearance);
                if (!moved) break;
            }
            return point;
        }

        /// <summary>Moves a point out of a box, grown by `radius`, through whichever side is closest.</summary>
        private static Vector2 PushOut(Vector2 p, Bounds b, float radius)
        {
            float toLeft = p.x - (b.min.x - radius);
            float toRight = (b.max.x + radius) - p.x;
            float toBottom = p.y - (b.min.y - radius);
            float toTop = (b.max.y + radius) - p.y;
            float best = Mathf.Min(Mathf.Min(toLeft, toRight), Mathf.Min(toBottom, toTop));

            if (best == toLeft) return new Vector2(b.min.x - radius - 0.01f, p.y);
            if (best == toRight) return new Vector2(b.max.x + radius + 0.01f, p.y);
            if (best == toBottom) return new Vector2(p.x, b.min.y - radius - 0.01f);
            return new Vector2(p.x, b.max.y + radius + 0.01f);
        }

        /// <summary>Called by the thrown bag when it touches the floor.</summary>
        public void BagLanded(Vector2 position, int money)
        {
            inFlight = false;
            returnAt = Time.time + returnTime;

            Detonate(position, money);

            dropped = Instantiate(droppedBagPrefab, position, Quaternion.identity, SceneContainers.GroundCards);
            dropped.Init(this, returnTime);
        }

        private void Detonate(Vector2 position, int money)
        {
            float radius = RadiusFor(money);
            float damage = DamageFor(money);

            var hit = new System.Collections.Generic.HashSet<Health>();
            foreach (var col in Physics2D.OverlapCircleAll(position, radius))
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || !hit.Add(target)) continue;

                Vector2 away = (Vector2)target.transform.position - position;
                float dist = away.magnitude;
                float falloff = Mathf.Lerp(1f, edgeDamage, Mathf.Clamp01(dist / radius));
                target.TakeDamage(damage * falloff, dist > 0.01f ? away / dist : Vector2.up);
            }

            ExplosionFx.Spawn(position, radius, circle, ring);

            int bills = Mathf.Clamp(money / 8, 12, 80);
            for (int i = 0; i < bills; i++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                float speed = radius * Random.Range(1.5f, 3.4f);
                int value = CardValues.All[Random.Range(0, CardValues.All.Length)];
                FlyingBill.Spawn(cardSet.Get(value), position + dir * 0.2f, dir * speed, Random.Range(0.6f, 1.0f));
            }

            if (CameraRig.Instance != null) CameraRig.Instance.Shake(shake);
        }

        /// <summary>The bag comes back with exactly the cards it had when it was thrown.</summary>
        public void ReturnBag()
        {
            if (Bag.HasBag) return;
            Bag.GiveBack(carried);
            if (aim.WeaponRenderer != null) aim.WeaponRenderer.enabled = true;
            if (dropped != null) Destroy(dropped.gameObject);
            dropped = null;
        }
    }
}
