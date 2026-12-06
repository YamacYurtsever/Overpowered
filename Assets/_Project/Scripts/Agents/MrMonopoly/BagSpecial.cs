using Unity.Netcode;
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
    public class BagSpecial : NetworkBehaviour, ISkillCooldown, ISkillAvailable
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
        private int[] carried = new int[0]; // what comes back with the bag
        private int[] thrownWith = new int[0]; // everything the bag held when it was thrown
        private bool inFlight;     // server: the bag is in the air
        private float returnAt;    // server: when the bag comes back by itself
        private bool localInFlight; // every machine: for the skill bar
        private float localReturnAt;

        public Bag Bag { get; private set; }

        // The bagless time is this skill's cooldown.
        public float CooldownDuration => returnTime;
        public float MaxRange => maxRange;
        public float EdgeDamage => edgeDamage;
        public float CooldownRemaining => Bag.HasBag ? 0f : localInFlight ? returnTime : Mathf.Max(0f, localReturnAt - Time.time);

        public float RadiusFor(int money) => radiusScale * Mathf.Sqrt(money);
        public float DamageFor(int money) => damageScale * Mathf.Sqrt(money);

        private void Awake()
        {
            Bag = GetComponent<Bag>();
            aim = GetComponent<PlayerAim>();
            status = GetComponent<StatusEffects>();
            health = GetComponent<Health>();
        }

        public override void OnNetworkSpawn() => Bag.Changed += OnBagChanged;
        public override void OnNetworkDespawn() => Bag.Changed -= OnBagChanged;

        // The bag is drawn in his hands only while he has it (on every machine)
        private void OnBagChanged()
        {
            if (aim.WeaponRenderer != null && !health.IsDead) aim.WeaponRenderer.enabled = Bag.HasBag;
        }

        public bool Available => Bag.HasBag && !localInFlight && Bag.Money > 0;

        private void Update()
        {
            if (IsServer && !Bag.HasBag && !inFlight && Time.time >= returnAt) ReturnBag();

            if (IsOwner && !MatchManager.Locked && !InputGate.Blocked && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame
                && Bag.HasBag && !localInFlight && Bag.Money > 0 && (status == null || !status.NoAbilities)
                && Camera.main != null && Mouse.current != null)
            {
                Vector2 mouse = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
                ThrowRpc(mouse, aim.WeaponPosition);
            }
        }

        [Rpc(SendTo.Server)]
        private void ThrowRpc(Vector2 mouse, Vector2 from)
        {
            if (health.IsDead || MatchManager.Locked || !Bag.HasBag || inFlight || Bag.Money <= 0) return;
            if (status != null && status.NoAbilities) return;

            from = Vector2.ClampMagnitude(from - (Vector2)transform.position, 2f) + (Vector2)transform.position;
            Vector2 to = from + Vector2.ClampMagnitude(mouse - from, maxRange);
            if ((to - from).magnitude < minRange) to = from + (to - from).normalized * minRange;
            to = FindReachable(to); // it may fly over walls, but it never lands where it cannot be picked up again

            int money = Bag.Money;
            float visualScale = aim.WeaponScale;
            thrownWith = Bag.TakeAll();
            carried = Bag.KeepBest(thrownWith, Bag.StartCount); // the blast uses all the money; only the best cards come back (unless it kills)
            inFlight = true;
            ThrownRpc(from, to, money, visualScale);
        }

        [Rpc(SendTo.Everyone)]
        private void ThrownRpc(Vector2 from, Vector2 to, int money, float visualScale)
        {
            localInFlight = true;
            AudioManager.Play("special_throw", from, 0.9f);
            var bag = Instantiate(thrownBagPrefab, from, Quaternion.identity, SceneContainers.Projectiles);
            bag.Launch(this, money, from, to, throwSpeed, visualScale);
            SpriteOutline.Add(bag.transform.Find("Visual").GetComponent<SpriteRenderer>(), NetPlayer.ColorOf(OwnerClientId), true, 0.018f);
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

        /// <summary>Server: called by the thrown bag when it touches the floor.</summary>
        public void BagLanded(Vector2 position, int money)
        {
            inFlight = false;
            if (Bag.HasBag) return; // he died and got a fresh bag while it was in the air
            returnAt = Time.time + returnTime;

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
                target.TakeDamage(damage * falloff, dist > 0.01f ? away / dist : Vector2.up, OwnerClientId);
                if (target.IsDead) carried = thrownWith; // an execution: the bag comes back with everything it held
            }

            ExplodedRpc(position, money);
        }

        /// <summary>Everyone: the blast, the flying bills and the bag lying on the floor.</summary>
        [Rpc(SendTo.Everyone)]
        private void ExplodedRpc(Vector2 position, int money)
        {
            localInFlight = false;
            localReturnAt = Time.time + returnTime;

            float radius = RadiusFor(money);
            float size = Mathf.Sqrt(money);
            AudioManager.Play("explosion", position, Mathf.Clamp(0.5f + size * 0.02f, 0.5f, 1f), Mathf.Clamp(1.3f - size * 0.02f, 0.6f, 1.2f), 0.03f);
            AudioManager.Play("bag_land", position, 0.8f);
            ExplosionFx.Spawn(position, radius, circle, ring);

            int bills = Mathf.Clamp(money / 8, 12, 80);
            for (int i = 0; i < bills; i++)
            {
                Vector2 dir = Random.insideUnitCircle.normalized;
                float speed = radius * Random.Range(1.5f, 3.4f);
                int value = CardValues.All[Random.Range(0, CardValues.All.Length)];
                FlyingBill.Spawn(cardSet.Get(value), position + dir * 0.2f, dir * speed, Random.Range(0.6f, 1.0f));
            }

            if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(shake);

            if (dropped != null) Destroy(dropped.gameObject);
            dropped = Instantiate(droppedBagPrefab, position, Quaternion.identity, SceneContainers.GroundCards);
            dropped.Init(this, returnTime);
            SpriteOutline.Add(dropped.GetComponentInChildren<SpriteRenderer>(), NetPlayer.ColorOf(OwnerClientId), true, 0.018f);
        }

        /// <summary>Server: the bag comes back with its best cards (at most as many as it started with).</summary>
        public void ReturnBag()
        {
            if (!IsServer || Bag.HasBag) return;
            Bag.GiveBack(carried);
            ReturnedRpc();
        }

        [Rpc(SendTo.Everyone)]
        private void ReturnedRpc()
        {
            localReturnAt = 0f;
            AudioManager.Play("bag_return", transform.position, 0.8f);
            if (dropped != null) Destroy(dropped.gameObject);
            dropped = null;
        }
    }
}
