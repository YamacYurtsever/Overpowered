using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A card in flight. It lands when it hits an enemy, hits a wall, or runs out of range.
    /// A hit on an enemy also drops extra cards of the same value (one by default, so a hit doubles the card).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class ThrownCard : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer sprite;
        [SerializeField, Min(0)] private int extraCardsOnHit = 1;
        [SerializeField] private float duplicateScatter = 0.8f;

        private int value;
        private Transform owner;
        private float damagePerDollar;
        private float maxRange;
        private GroundCard groundPrefab;
        private CardSet cardSet;
        private Vector2 start;
        private bool landed;

        public void Launch(int cardValue, Transform shooter, GroundCard ground, CardSet cards, Vector2 velocity, float range, float dmgPerDollar)
        {
            value = cardValue;
            owner = shooter;
            groundPrefab = ground;
            cardSet = cards;
            maxRange = range;
            damagePerDollar = dmgPerDollar;
            start = transform.position;
            sprite.sprite = cardSet.Get(cardValue);
            GetComponent<Rigidbody2D>().linearVelocity = velocity;
        }

        private void Update()
        {
            if (!landed && Vector2.Distance(start, transform.position) >= maxRange)
                Land(null);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (landed) return;
            if (owner != null && other.transform.IsChildOf(owner)) return;

            var health = other.GetComponentInParent<Health>();
            if (health != null)
            {
                if (health.IsDead) return;
                Vector2 dir = ((Vector2)other.transform.position - (Vector2)transform.position).normalized;
                health.TakeDamage(value * damagePerDollar, dir);
                Land(other.transform);
            }
            else if (!other.isTrigger)
            {
                Land(null); // wall
            }
        }

        private void Land(Transform enemy)
        {
            landed = true;
            Vector2 pos = transform.position;
            Spawn(pos);

            if (enemy != null)
            {
                for (int i = 0; i < extraCardsOnHit; i++)
                    Spawn((Vector2)enemy.position + Random.insideUnitCircle.normalized * Random.Range(0.3f, duplicateScatter));
            }
            Destroy(gameObject);
        }

        private void Spawn(Vector2 pos)
        {
            var card = Instantiate(groundPrefab, pos, Quaternion.identity, SceneContainers.GroundCards);
            card.Init(value, cardSet);
        }
    }
}
