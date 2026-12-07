using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A card lying on the floor, drawn on every machine. Only the server decides pickups and recall hits;
    /// the others just animate. Walking over a card puts it back in the bag (after a short delay).
    /// </summary>
    public class GroundCard : MonoBehaviour
    {
        /// <summary>Every card on the ground on this machine.</summary>
        public static readonly List<GroundCard> All = new List<GroundCard>();

        [SerializeField] private SpriteRenderer sprite;
        [SerializeField] private float pickupDelay = 0.5f;

        public uint Id { get; private set; }
        public ulong OwnerId { get; private set; }
        public int Value { get; private set; }

        private BagRecall recall;
        private readonly HashSet<Health> alreadyHit = new HashSet<Health>();
        private float recallSpeed;
        private float availableAt;
        private float popTimer;
        private Vector3 baseScale;
        private bool Authority => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        /// <summary>How many cards on the floor belong to this player.</summary>
        public static int CountOwnedBy(ulong owner)
        {
            int n = 0;
            foreach (var c in All) if (c.OwnerId == owner) n++;
            return n;
        }

        public void Init(uint id, ulong owner, int value, CardSet cardSet, bool pop)
        {
            Id = id;
            OwnerId = owner;
            SpriteOutline.Add(sprite, NetPlayer.ColorOf(owner), false, 0.02f);
            Value = value;
            sprite.sprite = cardSet.Get(value);
            transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            availableAt = Time.time + pickupDelay;
            baseScale = transform.localScale;
            popTimer = pop ? 0.15f : 0f;
            var joining = BagRecall.RecentFor(owner); // it was in the air when the recall started
            if (joining != null) BeginRecall(joining);
        }

        /// <summary>Sends this card flying back to the owner's bag. It hurts and stuns enemies on the way (server decides).</summary>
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
                if (Authority)
                {
                    recall.Bag.Add(Value);
                    CardWorld.Instance.Remove(Id); // everyone's copy goes with the list entry
                }
                else
                {
                    sprite.enabled = false; // arrived on this screen; the server removes the card for real
                    recall = null;
                    enabled = false;
                }
                return;
            }

            recallSpeed = Mathf.Min(recall.MaxSpeed, recallSpeed + recall.Acceleration * Time.deltaTime);
            Vector2 dir = to.normalized;
            transform.position = pos + dir * Mathf.Min(recallSpeed * Time.deltaTime, to.magnitude);
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f); // art points up
        }

        private void HitOnTheWay(Collider2D other)
        {
            if (!Authority || other.transform.IsChildOf(recall.transform)) return;
            var health = other.GetComponentInParent<Health>();
            if (health == null || health.IsDead || !alreadyHit.Add(health)) return;

            Vector2 dir = ((Vector2)health.transform.position - (Vector2)transform.position).normalized;
            health.TakeDamage(CardValues.Damage(Value, recall.BaseDamage, recall.DamagePerDollar), dir, recall.OwnerClientId);
            var status = health.GetComponent<StatusEffects>();
            if (status != null && !health.IsImmuneTo(recall.OwnerClientId)) status.Stun(recall.StunDuration);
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
            if (!Authority) return;
            if (recall != null) { HitOnTheWay(other); return; }
            if (Time.time < availableAt) return;
            var bag = other.GetComponentInParent<Bag>();
            if (bag == null || bag.OwnerClientId != OwnerId) return; // only the owner can pick a card up
            var health = bag.GetComponent<Health>();
            if (health != null && health.IsDead) return;
            if (!bag.HasBag) return;

            bag.Add(Value);
            CardWorld.Instance.Remove(Id);
            enabled = false; // do not pick it up twice before the list change arrives
        }
    }
}
