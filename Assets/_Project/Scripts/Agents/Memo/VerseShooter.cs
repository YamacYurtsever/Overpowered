using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>Memo's Primary (left click, hold): a small fan of verses toward the mouse. During Fervor they come faster and hit harder.</summary>
    public class VerseShooter : NetworkBehaviour, ISkillCooldown, IResetCooldown
    {
        [SerializeField] private float cooldown = 0.5f;
        [SerializeField] private int count = 3;
        [SerializeField] private float spread = 7f;
        [SerializeField] private float speed = 13f;
        [SerializeField] private float range = 8f;

        private VerseKit kit;
        private Fervor fervor;
        private PlayerAim aim;
        private Health health;
        private StatusEffects status;
        private float nextShot, serverNextShot;

        public float CooldownDuration => cooldown;
        /// <summary>Seconds between volleys right now (shorter during Fervor).</summary>
        public float CurrentInterval => fervor != null && fervor.Active ? Mathf.Min(cooldown, fervor.FireInterval) : cooldown;
        public float CooldownRemaining => Mathf.Max(0f, nextShot - Time.time);
        public int Count => count;
        public float Range => range;

        private void Awake()
        {
            kit = GetComponent<VerseKit>();
            fervor = GetComponent<Fervor>();
            aim = GetComponent<PlayerAim>();
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (!IsOwner || !IsSpawned || Mouse.current == null || !Mouse.current.leftButton.isPressed || Time.time < nextShot || !CanAct) return;
            if (InputGate.Blocked) return;
            nextShot = Time.time + CurrentInterval;
            ShootRpc(aim.AimDirection, aim.WeaponPosition);
        }

        [Rpc(SendTo.Server)]
        private void ShootRpc(Vector2 dir, Vector2 origin)
        {
            if (!CanAct || Time.time < serverNextShot - 0.08f) return;
            serverNextShot = Time.time + CurrentInterval;
            origin = Vector2.ClampMagnitude(origin - (Vector2)transform.position, 1.5f) + (Vector2)transform.position;
            float scale = fervor != null && fervor.Active ? fervor.DamageScale : 1f;
            kit.Launch(origin, dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right, count, spread, speed, range, 0, null, scale);
        }

        public void ResetCooldown() { nextShot = 0f; serverNextShot = 0f; }
    }
}
