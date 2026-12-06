using UnityEngine;

namespace Overpowered
{
    [RequireComponent(typeof(Health))]
    public class ShakeOnHit : MonoBehaviour
    {
        [SerializeField] private float shakePerDamage = 0.02f;

        private Health health;
        private void Awake() => health = GetComponent<Health>();
        private void OnEnable() => health.Damaged += OnDamaged;
        private void OnDisable() => health.Damaged -= OnDamaged;

        private void OnDamaged(float damage, Vector2 dir)
        {
            if (CameraRig.Instance != null) CameraRig.Instance.Shake(damage * shakePerDamage);
        }
    }
}
