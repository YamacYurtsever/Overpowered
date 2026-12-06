using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Aims at the mouse: flips the single body sprite and orbits the weapon around the player.
    /// </summary>
    public class PlayerAim : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Transform weapon;
        [SerializeField] private SpriteRenderer weaponRenderer;
        [SerializeField] private float orbitRadius = 0.6f;
        [SerializeField] private Vector2 orbitCenterOffset = new Vector2(0f, 0.1f);

        public Vector2 AimDirection { get; private set; } = Vector2.right;
        public Vector2 WeaponPosition => weapon != null ? (Vector2)weapon.position : (Vector2)transform.position;

        private Camera cam;

        private void Start() => cam = Camera.main;

        private void Update()
        {
            if (cam == null || Mouse.current == null) return;

            Vector2 mouse = cam.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            Vector2 center = (Vector2)transform.position + orbitCenterOffset;
            Vector2 dir = mouse - center;
            if (dir.sqrMagnitude > 0.0001f) AimDirection = dir.normalized;

            bool faceLeft = AimDirection.x < 0f;
            if (body != null) body.flipX = faceLeft;

            if (weapon != null)
            {
                weapon.position = center + AimDirection * orbitRadius;
                float angle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
                weapon.rotation = Quaternion.Euler(0f, 0f, angle);
                if (weaponRenderer != null) weaponRenderer.flipY = faceLeft;
            }
        }
    }
}
