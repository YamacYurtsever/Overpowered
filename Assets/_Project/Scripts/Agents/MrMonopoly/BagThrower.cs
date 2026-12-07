using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Primary (left click): throws the next card in the bag queue.
    /// The owner asks, the server checks (cooldown, stun, bag) and takes the card, then tells everyone to draw the throw.
    /// </summary>
    [RequireComponent(typeof(PlayerAim), typeof(Bag))]
    public class BagThrower : NetworkBehaviour, ISkillCooldown, IResetCooldown, ISkillAvailable
    {
        [SerializeField] private ThrownCard thrownPrefab;
        [SerializeField] private CardSet cardSet;
        [SerializeField] private float cooldown = 0.3f;
        [SerializeField] private float throwSpeed = 12f;
        [SerializeField] private float range = 9f;
        [Tooltip("Damage every card deals, whatever its value.")]
        [SerializeField] private float baseDamage = 22.5f;
        [Tooltip("Extra damage for each $1 of the card's value.")]
        [SerializeField] private float damagePerDollar = 0.5f;
        [Tooltip("The server accepts a throw this early, to forgive network jitter.")]
        [SerializeField] private float cooldownTolerance = 0.08f;

        public float CooldownDuration => cooldown;
        public float Range => range;
        public float BaseDamage => baseDamage;
        public float DamagePerDollar => damagePerDollar;
        public float CooldownRemaining => Mathf.Max(0f, nextThrow - Time.time);

        private static BagThrower announcer;
        private PlayerAim aim;
        private Bag bag;
        private StatusEffects status;
        private Health health;
        private float nextThrow;       // the owner's own timer, for the skill bar
        private float serverNextThrow; // the server's timer, the one that counts
        private static uint nextThrowId;

        private void Awake()
        {
            aim = GetComponent<PlayerAim>();
            bag = GetComponent<Bag>();
            status = GetComponent<StatusEffects>();
            health = GetComponent<Health>();
        }

        public bool Available => bag.HasBag && bag.Count > 0;

        private void Update()
        {
            if (!IsOwner || MatchManager.Locked || InputGate.Blocked || Mouse.current == null || !Mouse.current.leftButton.isPressed || Time.time < nextThrow) return;
            if (status != null && status.NoAbilities) return;
            if (!bag.HasBag || bag.Count == 0) return;

            nextThrow = Time.time + cooldown;
            ThrowRpc(aim.AimDirection, aim.WeaponPosition);
        }

        [Rpc(SendTo.Server)]
        private void ThrowRpc(Vector2 dir, Vector2 origin)
        {
            if (health.IsDead || MatchManager.Locked || (status != null && status.NoAbilities) || !bag.HasBag) return;
            if (Time.time < serverNextThrow - cooldownTolerance) return;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            origin = Vector2.ClampMagnitude(origin - (Vector2)transform.position, 2f) + (Vector2)transform.position; // cannot throw from across the map
            if (!bag.TryTakeNext(out int value)) return;

            serverNextThrow = Time.time + cooldown;
            announcer = this;
            ThrownRpc(++nextThrowId, value, origin, dir);
        }

        [Rpc(SendTo.Everyone)]
        private void ThrownRpc(uint throwId, int value, Vector2 origin, Vector2 dir)
        {
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            var card = Instantiate(thrownPrefab, origin, Quaternion.Euler(0f, 0f, angle - 90f), SceneContainers.Projectiles); // art points up
            card.Launch(throwId, value, transform, cardSet, dir * throwSpeed, range, baseDamage, damagePerDollar);
            AudioManager.Play("throw", origin, 0.7f, 0.9f + value * 0.01f);
        }

        [Rpc(SendTo.Everyone)]
        private void LandedRpc(uint throwId) => ThrownCard.Remove(throwId);

        /// <summary>Server: tells every machine that a thrown card has landed.</summary>
        public static void AnnounceLanded(uint throwId)
        {
            if (announcer != null) announcer.LandedRpc(throwId);
        }

        public void ResetCooldown() { nextThrow = 0f; serverNextThrow = 0f; }
    }
}
