using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>Temporary left-click shooter for M1 feel testing. Replaced by the bag in M2.1.</summary>
    [RequireComponent(typeof(PlayerAim))]
    public class TestShooter : MonoBehaviour
    {
        [SerializeField] private TestProjectile projectilePrefab;
        [SerializeField] private float speed = 8f;
        [SerializeField] private float cooldown = 0.25f;

        private PlayerAim aim;
        private float nextShot;

        private void Awake() => aim = GetComponent<PlayerAim>();

        private void Update()
        {
            if (Mouse.current == null || projectilePrefab == null) return;
            if (!Mouse.current.leftButton.isPressed || Time.time < nextShot) return;

            nextShot = Time.time + cooldown;
            float angle = Mathf.Atan2(aim.AimDirection.y, aim.AimDirection.x) * Mathf.Rad2Deg;
            var p = Instantiate(projectilePrefab, aim.WeaponPosition, Quaternion.Euler(0f, 0f, angle - 90f)); // sprite art points up, not right
            p.Owner = transform;
            p.GetComponent<Rigidbody2D>().linearVelocity = aim.AimDirection * speed;
        }
    }
}
