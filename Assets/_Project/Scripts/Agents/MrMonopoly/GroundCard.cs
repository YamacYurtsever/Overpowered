using System.Collections.Generic;
using UnityEngine;

namespace Overpowered
{
    /// <summary>A card lying on the floor. Walking over it puts it back in the bag (after a short delay).</summary>
    public class GroundCard : MonoBehaviour
    {
        /// <summary>Every card on the ground right now. Recall (2.3) and the debug counter read this.</summary>
        public static readonly List<GroundCard> All = new List<GroundCard>();

        [SerializeField] private SpriteRenderer sprite;
        [SerializeField] private float pickupDelay = 0.5f;

        public int Value { get; private set; }

        private float availableAt;
        private float popTimer;
        private Vector3 baseScale;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        public void Init(int value, CardSet cardSet)
        {
            Value = value;
            sprite.sprite = cardSet.Get(value);
            transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            availableAt = Time.time + pickupDelay;
            baseScale = transform.localScale;
            popTimer = 0.15f;
        }

        private void Update()
        {
            if (popTimer <= 0f) return;
            popTimer -= Time.deltaTime;
            float k = Mathf.Clamp01(popTimer / 0.15f);
            transform.localScale = baseScale * (1f + 0.4f * k);
            if (popTimer <= 0f) transform.localScale = baseScale;
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            if (Time.time < availableAt) return;
            var bag = other.GetComponentInParent<Bag>();
            if (bag == null) return;
            var health = bag.GetComponent<Health>();
            if (health != null && health.IsDead) return;

            bag.Add(Value);
            Destroy(gameObject);
        }
    }
}
