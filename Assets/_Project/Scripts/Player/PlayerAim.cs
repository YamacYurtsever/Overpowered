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

        /// <summary>Uniform scale of the weapon. The orbit widens with it so a big bag does not overlap the body.</summary>
        public float WeaponScale { get; set; } = 1f;
        [SerializeField] private float orbitGrowthPerScale = 0.2f;

        public SpriteRenderer WeaponRenderer => weaponRenderer;
        public Transform Weapon => weapon;
        public Vector2 OrbitCenter => (Vector2)transform.position + orbitCenterOffset;
        public SpriteRenderer Body => body;
        public Vector2 AimDirection { get; private set; } = Vector2.right;
        public Vector2 WeaponPosition => weapon != null ? (Vector2)weapon.position : (Vector2)transform.position;

        private Camera cam;

        private void Start() => cam = Camera.main;

        /// <summary>True for another player's copy: the direction comes from the network instead of the mouse.</summary>
        public bool Remote { get; set; }

        public void SetRemoteAim(Vector2 dir)
        {
            if (dir.sqrMagnitude > 0.0001f) AimDirection = dir.normalized;
        }

        private void Update()
        {
            Vector2 center = (Vector2)transform.position + orbitCenterOffset;
            if (!Remote)
            {
                if (cam == null || Mouse.current == null) return;
                Vector2 mouse = cam.ScreenToWorldPoint(Mouse.current.position.ReadValue());
                Vector2 dir = mouse - center;
                if (dir.sqrMagnitude > 0.0001f) AimDirection = dir.normalized;
            }

            bool faceLeft = AimDirection.x < 0f;
            if (body != null) body.flipX = faceLeft;

            if (weapon != null)
            {
                weapon.localScale = Vector3.one * WeaponScale;
                weapon.position = center + AimDirection * (orbitRadius + orbitGrowthPerScale * (WeaponScale - 1f));
                float angle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
                weapon.rotation = Quaternion.Euler(0f, 0f, angle);
                if (weaponRenderer != null) weaponRenderer.flipY = faceLeft;
            }
        }
    }
}
