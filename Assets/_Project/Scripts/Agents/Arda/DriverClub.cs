using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Arda's Special (space): for a while his golf club becomes a huge driver: bigger swings that hit much harder,
    /// and holding Primary spins him in place (see GolfSwing).
    /// </summary>
    public class DriverClub : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset
    {
        [SerializeField] private Sprite clubSprite;
        [SerializeField] private Sprite driverSprite;
        [SerializeField] private float duration = 7f;
        [SerializeField] private float cooldown = 22f;

        private readonly NetworkVariable<bool> active = new NetworkVariable<bool>(false);
        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private ScubaDive dive;
        private float readyAt, serverReadyAt, serverEndsAt, localEndsAt;
        private bool showing;

        public bool Active => active.Value;
        public float Duration => duration;
        public float TimeLeft => active.Value ? Mathf.Max(0f, localEndsAt - Time.time) : 0f;
        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            dive = GetComponent<ScubaDive>();
        }

        public override void OnNetworkSpawn()
        {
            active.OnValueChanged += OnActive;
            if (IsServer) health.Died += End;
        }

        public override void OnNetworkDespawn()
        {
            active.OnValueChanged -= OnActive;
            if (IsServer) health.Died -= End;
        }

        private void OnActive(bool was, bool now)
        {
            if (now) localEndsAt = Time.time + duration;
            if (now) AudioManager.Play("driver", transform.position, 1f);
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (dive == null || !dive.Diving);

        private void Update()
        {
            if (IsOwner && IsSpawned && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame
                && !InputGate.Blocked && Time.time >= readyAt && CanAct && !active.Value)
            {
                readyAt = Time.time + cooldown;
                ActivateRpc();
            }
            if (IsServer && active.Value && Time.time >= serverEndsAt) End();
        }

        [Rpc(SendTo.Server)]
        private void ActivateRpc()
        {
            if (active.Value || !CanAct || Time.time < serverReadyAt - 0.2f) return;
            serverReadyAt = Time.time + cooldown;
            serverEndsAt = Time.time + duration;
            active.Value = true;
        }

        private void End() { if (IsServer && active.Value) active.Value = false; }

        public void ResetForMatch() { End(); readyAt = 0f; serverReadyAt = 0f; }

        // The club in his hands, on every machine
        private void LateUpdate()
        {
            bool on = IsSpawned && active.Value;
            if (on == showing || aim.WeaponRenderer == null) return;
            showing = on;
            aim.WeaponRenderer.sprite = on ? driverSprite : clubSprite;
        }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }
    }
}
