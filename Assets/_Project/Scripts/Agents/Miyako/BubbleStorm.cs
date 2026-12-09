using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>Miyako's Special (space): bubbles burst out in every direction. No resource, only a cooldown.
    /// It sets up her dash, which then runs through all of them.</summary>
    public class BubbleStorm : NetworkBehaviour, ISkillCooldown, IResetCooldown
    {
        [SerializeField] private float cooldown = 12f;
        [SerializeField] private int count = 20;
        [SerializeField] private float minSpeed = 7f;
        [SerializeField] private float maxSpeed = 17f;
        [SerializeField] private float decel = 2.2f;
        [SerializeField] private float life = 5f;

        private BubbleKit kit;
        private BubbleDash dash;
        private Health health;
        private StatusEffects status;
        private float readyAt, serverReadyAt;

        public float CooldownDuration => cooldown;
        public int Count => count;
        public float Life => life;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);

        private void Awake()
        {
            kit = GetComponent<BubbleKit>();
            dash = GetComponent<BubbleDash>();
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (dash == null || !dash.Dashing);

        private void Update()
        {
            if (!IsOwner || !IsSpawned || Keyboard.current == null || !Keyboard.current.spaceKey.wasPressedThisFrame || Time.time < readyAt || !CanAct) return;
            if (InputGate.Blocked) return;
            readyAt = Time.time + cooldown;
            StormRpc();
        }

        [Rpc(SendTo.Server)]
        private void StormRpc()
        {
            if (!CanAct || Time.time < serverReadyAt - 0.2f) return;
            serverReadyAt = Time.time + cooldown;
            kit.Storm(transform.position, count, minSpeed, maxSpeed, decel, life);
        }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }
    }
}
