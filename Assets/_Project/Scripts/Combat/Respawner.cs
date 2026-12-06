using System.Collections;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Test-only: brings an entity back at its start position after dying. M4 replaces this for players.</summary>
    [RequireComponent(typeof(Health))]
    public class Respawner : MonoBehaviour
    {
        [SerializeField] private float delay = 1.5f;

        private Health health;
        private Rigidbody2D rb;
        private Vector3 home;

        private void Awake()
        {
            health = GetComponent<Health>();
            rb = GetComponent<Rigidbody2D>();
            home = transform.position;
        }

        private void OnEnable() => health.Died += OnDied;
        private void OnDisable() => health.Died -= OnDied;
        private void OnDied() => StartCoroutine(Respawn());

        private IEnumerator Respawn()
        {
            yield return new WaitForSeconds(delay);
            if (rb != null) rb.linearVelocity = Vector2.zero;
            transform.position = home;
            health.ResetHealth();
        }
    }
}
