using UnityEngine;

namespace Overpowered
{
    /// <summary>Flashes a sprite white when its Health takes damage.</summary>
    [RequireComponent(typeof(Health))]
    public class HitFlash : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer target;
        [SerializeField] private float duration = 0.1f;

        private Health health;
        private float timer;
        private Color baseColor = Color.white;

        private void Awake()
        {
            health = GetComponent<Health>();
            if (target != null) baseColor = target.color;
        }

        private void OnEnable() => health.Damaged += OnDamaged;
        private void OnDisable() => health.Damaged -= OnDamaged;

        private void OnDamaged(float damage, Vector2 dir)
        {
            timer = duration;
            if (target != null) target.color = new Color(3f, 3f, 3f, 1f);
        }

        private void Update()
        {
            if (timer <= 0f) return;
            timer -= Time.deltaTime;
            if (timer <= 0f && target != null) target.color = baseColor;
        }
    }
}
