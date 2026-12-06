using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>Miley's Primary (left click, hold): blow a bubble toward the mouse.</summary>
    public class BubbleShooter : NetworkBehaviour, ISkillCooldown, IResetCooldown
    {
        [SerializeField] private float cooldown = 0.28f;
        [SerializeField] private float speed = 14f;
        [Tooltip("How quickly a bubble slows down. Its range is speed / decel.")]
        [SerializeField] private float decel = 3.2f;
        [SerializeField] private float life = 3.5f;

        private BubbleKit kit;
        private BubbleDash dash;
        private PlayerAim aim;
        private Health health;
        private StatusEffects status;
        private float nextShot, serverNextShot;

        public float CooldownDuration => cooldown;
        public float Range => speed / decel;
        public float Life => life;
        public float CooldownRemaining => Mathf.Max(0f, nextShot - Time.time);

        private void Awake()
        {
            kit = GetComponent<BubbleKit>();
            dash = GetComponent<BubbleDash>();
            aim = GetComponent<PlayerAim>();
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (dash == null || !dash.Dashing);

        private void Update()
        {
            if (!IsOwner || !IsSpawned || Mouse.current == null || !Mouse.current.leftButton.isPressed || Time.time < nextShot || !CanAct) return;
            if (InputGate.Blocked) return;
            nextShot = Time.time + cooldown;
            ShootRpc(aim.AimDirection, aim.WeaponPosition);
        }

        [Rpc(SendTo.Server)]
        private void ShootRpc(Vector2 dir, Vector2 origin)
        {
            if (!CanAct || Time.time < serverNextShot - 0.08f) return;
            serverNextShot = Time.time + cooldown;
            origin = Vector2.ClampMagnitude(origin - (Vector2)transform.position, 1.5f) + (Vector2)transform.position;
            kit.Launch(origin, dir, speed, decel, life);
        }

        public void ResetCooldown() { nextShot = 0f; serverNextShot = 0f; }
    }
}
