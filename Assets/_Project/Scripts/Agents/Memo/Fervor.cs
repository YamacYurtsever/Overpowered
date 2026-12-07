using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Memo's Secondary (right click): for a few seconds his verses come faster, hit harder and turn red, and he moves a
    /// little slower. The server runs the timer and everyone sees the red book; the shooter reads Active to fire faster
    /// and to make stronger verses. The faster fire also earns believers sooner.
    /// </summary>
    public class Fervor : NetworkBehaviour, ISkillCooldown, IResetCooldown
    {
        [SerializeField] private float duration = 2f;
        [SerializeField] private float cooldown = 12f;
        [Tooltip("Seconds between volleys while it lasts (his normal rate is on the shooter).")]
        [SerializeField] private float fireInterval = 0.15f;
        [Tooltip("Verse damage is multiplied by this while it lasts.")]
        [SerializeField] private float damageScale = 2f;
        [Tooltip("He moves at this fraction of his speed while it lasts.")]
        [SerializeField] private float speedFactor = 0.8f;

        private readonly NetworkVariable<bool> active = new NetworkVariable<bool>(false);
        private Health health;
        private PlayerAim aim;
        private PlayerController move;
        private StatusEffects status;
        private float readyAt, serverReadyAt, serverEndsAt;
        private bool tinted;

        public bool Active => IsSpawned && active.Value;
        public float Duration => duration;
        public float CooldownDuration => cooldown;
        public float FireInterval => fireInterval;
        public float DamageScale => damageScale;
        public float SpeedFactor => speedFactor;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);

        private void Awake()
        {
            health = GetComponent<Health>();
            aim = GetComponent<PlayerAim>();
            move = GetComponent<PlayerController>();
            status = GetComponent<StatusEffects>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) health.Died += End;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) health.Died -= End;
            if (IsOwner && move != null) move.SpeedMultiplier = 1f;
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (IsOwner && IsSpawned && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame
                && Time.time >= readyAt && CanAct && !InputGate.Blocked)
            {
                readyAt = Time.time + cooldown;
                FervorRpc();
            }
            if (IsServer && active.Value && Time.time >= serverEndsAt) active.Value = false;
            if (IsOwner && IsSpawned) move.SpeedMultiplier = active.Value ? speedFactor : 1f; // movement is the owner's
        }

        [Rpc(SendTo.Server)]
        private void FervorRpc()
        {
            if (!CanAct || Time.time < serverReadyAt - 0.2f) return;
            serverReadyAt = Time.time + cooldown;
            serverEndsAt = Time.time + duration;
            active.Value = true;
            FervorStartedRpc();
        }

        [Rpc(SendTo.Everyone)]
        private void FervorStartedRpc() => AudioManager.Play("driver", transform.position, IsOwner ? 0.7f : 0.45f, 1.25f, 0.05f);

        /// <summary>Server: it ends early (he died).</summary>
        public void End() { if (IsServer && active.Value) active.Value = false; }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }

        // His book glows red while it lasts, on every machine
        private void LateUpdate()
        {
            bool on = Active;
            if (on == tinted || aim == null || aim.WeaponRenderer == null) return;
            tinted = on;
            aim.WeaponRenderer.color = on ? new Color(1f, 0.45f, 0.4f) : Color.white;
        }
    }
}
