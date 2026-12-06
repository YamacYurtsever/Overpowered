using UnityEngine;

namespace Overpowered
{
    [RequireComponent(typeof(Health))]
    public class ShakeOnHit : Unity.Netcode.NetworkBehaviour
    {
        [Tooltip("Shake = shakeScale * sqrt(damage), so big hits shake a bit more but not proportionally more.")]
        [SerializeField] private float shakeScale = 0.06f;
        [SerializeField] private float maxShakePerHit = 0.25f;

        private Health health;
        private void Awake() => health = GetComponent<Health>();
        private void OnEnable() => health.Damaged += OnDamaged;
        private void OnDisable() => health.Damaged -= OnDamaged;

        private void OnDamaged(float damage, Vector2 dir)
        {
            if (!IsOwner) return; // only the player who was hit feels it
            if (CameraRig.Instance != null) CameraRig.Instance.Shake(Mathf.Min(maxShakePerHit, shakeScale * Mathf.Sqrt(damage)));
        }
    }
}
