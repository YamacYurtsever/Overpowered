using System.Collections;
using UnityEngine;

namespace Overpowered
{
    /// <summary>On death: shake, disable control and collision, shrink-and-fade the visuals. Reverses on revive.</summary>
    [RequireComponent(typeof(Health))]
    public class DeathEffect : Unity.Netcode.NetworkBehaviour
    {
        [SerializeField] private Behaviour[] disableOnDeath;
        [SerializeField] private Collider2D[] collidersToDisable;
        [SerializeField] private SpriteRenderer[] visuals;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private float duration = 0.4f;
        [SerializeField] private float shake = 0.5f;

        private Health health;
        private Rigidbody2D rb;
        private Vector3 baseScale = Vector3.one;
        private Coroutine routine;
        private readonly System.Collections.Generic.List<Behaviour> disabledByUs = new System.Collections.Generic.List<Behaviour>();

        private void Awake()
        {
            health = GetComponent<Health>();
            rb = GetComponent<Rigidbody2D>();
            if (visualRoot != null) baseScale = visualRoot.localScale;
        }

        private void OnEnable() { health.Died += OnDied; health.Revived += OnRevived; }
        private void OnDisable() { health.Died -= OnDied; health.Revived -= OnRevived; }

        private void OnDied()
        {
            disabledByUs.Clear();
            foreach (var b in disableOnDeath)
                if (b != null && b.enabled) { b.enabled = false; disabledByUs.Add(b); }
            foreach (var c in collidersToDisable) if (c != null) c.enabled = false;
            if (rb != null) rb.linearVelocity = Vector2.zero;
            if (CameraRig.Instance != null && NetworkObject != null && NetworkObject.IsOwner) CameraRig.Instance.Shake(shake);
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(Fade());
        }

        private IEnumerator Fade()
        {
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                float k = 1f - t / duration;
                if (visualRoot != null) visualRoot.localScale = baseScale * Mathf.Lerp(0.2f, 1f, k);
                foreach (var v in visuals)
                    if (v != null) { var c = v.color; c.a = k; v.color = c; }
                yield return null;
            }
            foreach (var v in visuals) if (v != null) v.enabled = false;
        }

        private void OnRevived()
        {
            if (routine != null) StopCoroutine(routine);
            if (visualRoot != null) visualRoot.localScale = baseScale;
            foreach (var v in visuals)
                if (v != null) { v.enabled = true; var c = v.color; c.a = 1f; v.color = c; }
            foreach (var b in disabledByUs) if (b != null) b.enabled = true;
            disabledByUs.Clear();
            foreach (var c in collidersToDisable) if (c != null) c.enabled = true;
        }
    }
}
