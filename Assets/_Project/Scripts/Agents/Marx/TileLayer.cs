using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Marx's Secondary (right click, hold): lays a tile on each new cell he walks onto. A crop field if his next attack
    /// is the sickle, a train track if it is the hammer (attack once, even at nothing, to switch). The owner says when
    /// the button is held; the server lays the tiles under his synced position and checks every rule (see TileWorld).
    /// Each tile uses a charge. Charges come back one at a time, one per `chargeTime`, so an empty set takes
    /// `maxCharges` rounds to refill.
    /// </summary>
    public class TileLayer : NetworkBehaviour, ISkillCooldown, ISkillCharges, IMatchReset
    {
        [SerializeField] private int maxCharges = 5;
        [Tooltip("Seconds for one charge to come back.")]
        [SerializeField] private float chargeTime = 3f;

        private readonly NetworkVariable<byte> charges = new NetworkVariable<byte>(5);
        private readonly NetworkVariable<double> nextChargeAt = new NetworkVariable<double>(0); // server time
        private Health health;
        private StatusEffects status;
        private SickleHammer weapon;
        private bool sentHeld, serverHeld;

        public int Charges => charges.Value;
        public int MaxCharges => maxCharges;
        public float ChargeTime => chargeTime;
        /// <summary>Seconds until the next charge comes back (0 when full).</summary>
        public float NextChargeIn => charges.Value >= maxCharges || !IsSpawned ? 0f : Mathf.Max(0f, (float)(nextChargeAt.Value - NetworkManager.ServerTime.Time));
        public float CooldownDuration => chargeTime;
        /// <summary>The time until the next charge, whenever one is coming back (the skill bar keeps it usable while charges are left).</summary>
        public float CooldownRemaining => NextChargeIn;
        /// <summary>What he lays right now (follows the weapon in his hand).</summary>
        public byte Kind => weapon != null && weapon.HammerNext ? TileData.Track : TileData.Field;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            weapon = GetComponent<SickleHammer>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) charges.Value = (byte)maxCharges;
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner)
            {
                var m = Mouse.current;
                bool held = m != null && m.rightButton.isPressed && !InputGate.Blocked && CanAct;
                if (held != sentHeld) { sentHeld = held; HoldRpc(held); }
            }
            if (!IsServer) return;

            double now = NetworkManager.ServerTime.Time;
            if (charges.Value < maxCharges && now >= nextChargeAt.Value)
            {
                charges.Value++;
                if (charges.Value < maxCharges) nextChargeAt.Value += chargeTime;
            }
            if (serverHeld && charges.Value > 0 && CanAct && TileWorld.Instance != null
                && TileWorld.Instance.TryLay(TileWorld.CellOf(transform.position), Kind, OwnerClientId))
            {
                if (charges.Value == maxCharges) nextChargeAt.Value = now + chargeTime; // the refill starts with the first tile used
                charges.Value--;
            }
        }

        [Rpc(SendTo.Server)]
        private void HoldRpc(bool held) => serverHeld = held;

        public void ResetForMatch() => charges.Value = (byte)maxCharges;

        public override void OnNetworkDespawn() => serverHeld = false;
    }
}
