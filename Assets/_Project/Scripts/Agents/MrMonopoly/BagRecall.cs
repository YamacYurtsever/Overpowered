using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Secondary (right click): every card on the ground flies back into the bag,
    /// damaging and stunning each enemy it passes through. (The walk-over pickup lives on GroundCard.)
    /// </summary>
    [RequireComponent(typeof(Bag))]
    public class BagRecall : NetworkBehaviour, ISkillCooldown, IResetCooldown, ISkillAvailable
    {
        // A card that lands just after a recall started (one that was still in the air) joins it
        private static readonly System.Collections.Generic.Dictionary<ulong, (BagRecall recall, float at)> recent =
            new System.Collections.Generic.Dictionary<ulong, (BagRecall, float)>();

        public static BagRecall RecentFor(ulong owner) =>
            recent.TryGetValue(owner, out var r) && r.recall != null && Time.time - r.at < 0.6f ? r.recall : null;

        [SerializeField] private float cooldown = 3f;
        [Tooltip("Damage every returning card deals, whatever its value.")]
        [SerializeField] private float baseDamage = 22.5f;
        [Tooltip("Extra damage for each $1 of the card's value.")]
        [SerializeField] private float damagePerDollar = 0.5f;
        [SerializeField] private float stunDuration = 1f;
        [SerializeField] private float startSpeed = 10f;
        [SerializeField] private float maxSpeed = 28f;
        [SerializeField] private float acceleration = 40f;
        [SerializeField] private float shake = 0.2f;

        private float readyAt;
        private float serverReadyAt;
        private StatusEffects status;
        private Health health;

        public Bag Bag { get; private set; }
        public Vector2 Target => (Vector2)transform.position + new Vector2(0f, 0.1f);
        public float BaseDamage => baseDamage;
        public float DamagePerDollar => damagePerDollar;
        public float StunDuration => stunDuration;
        public float StartSpeed => startSpeed;
        public float MaxSpeed => maxSpeed;
        public float Acceleration => acceleration;
        public bool OwnerDead => health != null && health.IsDead;
        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);
        public bool Available => Bag.HasBag && HasCardsOut;
        private bool HasCardsOut => GroundCard.CountOwnedBy(OwnerClientId) > 0 || ThrownCard.CountOwnedBy(OwnerClientId) > 0;

        private void Awake()
        {
            Bag = GetComponent<Bag>();
            status = GetComponent<StatusEffects>();
            health = GetComponent<Health>();
        }

        private void Update()
        {
            if (IsOwner && !MatchManager.Locked && !InputGate.Blocked && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame && CanTry())
            {
                readyAt = Time.time + cooldown; // the owner's skill bar starts at once; the server decides for real
                RecallRpc();
            }
        }

        private bool CanTry()
        {
            if (Time.time < readyAt) return false;
            if (status != null && status.NoAbilities) return false;
            return Bag.HasBag && HasCardsOut;
        }

        [Rpc(SendTo.Server)]
        private void RecallRpc()
        {
            if (health.IsDead || MatchManager.Locked || Time.time < serverReadyAt - 0.08f) return;
            if (status != null && status.NoAbilities) return;
            if (!Bag.HasBag || !HasCardsOut) return;

            serverReadyAt = Time.time + cooldown;
            ThrownCard.LandAllOwnedBy(OwnerClientId); // cards still in the air drop and come back too
            StartedRpc();
        }

        /// <summary>Every machine sends its own copies of the cards flying back. The server's copies are the ones that count.</summary>
        [Rpc(SendTo.Everyone)]
        private void StartedRpc()
        {
            recent[OwnerClientId] = (this, Time.time);
            foreach (var card in GroundCard.All.ToArray())
                if (card.OwnerId == OwnerClientId) card.BeginRecall(this); // your own cards only
            AudioManager.Play("recall", transform.position, 0.9f);
            if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(shake);
        }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }
    }
}
