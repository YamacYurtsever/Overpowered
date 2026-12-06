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

        private BagRecall recall;
        private readonly HashSet<Health> alreadyHit = new HashSet<Health>();
        private float recallSpeed;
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

        /// <summary>Sends this card flying back to the owner's bag. It hurts and stuns enemies on the way.</summary>
        public void BeginRecall(BagRecall owner)
        {
            recall = owner;
            recallSpeed = owner.StartSpeed;
            alreadyHit.Clear();
            popTimer = 0f;
            transform.localScale = baseScale;
        }

        private void FlyBack()
        {
            if (recall == null || recall.OwnerDead) { recall = null; return; } // owner gone: just lie here again

            Vector2 pos = transform.position;
            Vector2 to = recall.Target - pos;
            if (to.magnitude < 0.45f)
            {
                recall.Bag.Add(Value);
                Destroy(gameObject);
                return;
            }

            recallSpeed = Mathf.Min(recall.MaxSpeed, recallSpeed + recall.Acceleration * Time.deltaTime);
            Vector2 dir = to.normalized;
            transform.position = pos + dir * Mathf.Min(recallSpeed * Time.deltaTime, to.magnitude);
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f); // art points up
        }

        private void HitOnTheWay(Collider2D other)
        {
            if (other.transform.IsChildOf(recall.transform)) return;
            var health = other.GetComponentInParent<Health>();
            if (health == null || health.IsDead || !alreadyHit.Add(health)) return;

            Vector2 dir = ((Vector2)health.transform.position - (Vector2)transform.position).normalized;
            health.TakeDamage(Value * recall.DamagePerDollar, dir);
            var status = health.GetComponent<StatusEffects>();
            if (status != null) status.Stun(recall.StunDuration);
        }

        private void Update()
        {
            if (recall != null) { FlyBack(); return; }
            if (popTimer <= 0f) return;
            popTimer -= Time.deltaTime;
            float k = Mathf.Clamp01(popTimer / 0.15f);
            transform.localScale = baseScale * (1f + 0.4f * k);
            if (popTimer <= 0f) transform.localScale = baseScale;
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            if (recall != null) { HitOnTheWay(other); return; }
            if (Time.time < availableAt) return;
            var bag = other.GetComponentInParent<Bag>();
            if (bag == null) return;
            var health = bag.GetComponent<Health>();
            if (health != null && health.IsDead) return;
            if (!bag.HasBag) return;

            bag.Add(Value);
            Destroy(gameObject);
        }
    }
}
