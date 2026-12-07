using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A card in flight, drawn on every machine. Only the server decides what it hits: on an enemy it deals damage and
    /// lands, tripling the card (two extra by default). Other machines remove their copy when told it landed,
    /// or when it hits a wall or runs out of range.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class ThrownCard : MonoBehaviour
    {
        private static readonly Dictionary<uint, ThrownCard> InFlight = new Dictionary<uint, ThrownCard>();

        [SerializeField] private SpriteRenderer sprite;
        [SerializeField, Min(0)] private int extraCardsOnHit = 2;
        [SerializeField] private float duplicateScatter = 0.8f;

        private uint id;
        private int value;
        private Transform owner;
        private Transform thrower;   // who threw it (the owner changes when Arda knocks it back)
        private bool bounced;        // it has hit the center mirror: it can now hurt whoever it came from
        private ulong ownerId = Health.NoAttacker;
        private float baseDamage;
        private float damagePerDollar;
        private float maxRange;
        private Vector2 start;
        private bool landed;
        private bool deflected;
        private float speed;

        public uint Id => id;
        public Vector2 Position => transform.position;
        /// <summary>Who it hurts for (the thrower, or whoever knocked it back).</summary>
        public ulong HitterId => AttackerId();
        public static List<ThrownCard> Flying()
        {
            var list = new List<ThrownCard>();
            foreach (var c in InFlight.Values) if (c != null && !c.landed) list.Add(c);
            return list;
        }

        /// <summary>Every machine: knocked back from `pos` along `dir` by another player. It flies its full range again and
        /// hurts for them; where it lands it is still the thrower's card.</summary>
        public static void Deflect(uint throwId, Vector2 pos, Vector2 dir, Transform by)
        {
            if (!InFlight.TryGetValue(throwId, out var c) || c == null || c.landed) return;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            c.owner = by;
            c.deflected = true;
            c.start = pos;
            c.transform.position = pos;
            c.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
            var rb = c.GetComponent<Rigidbody2D>();
            rb.position = pos;
            rb.linearVelocity = dir * c.speed;
        }
        private bool Authority => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        public void Launch(uint throwId, int cardValue, Transform shooter, CardSet cards, Vector2 velocity, float range, float dmgBase, float dmgPerDollar)
        {
            id = throwId;
            value = cardValue;
            owner = shooter;
            thrower = shooter;
            var shooterObject = shooter.GetComponent<NetworkObject>();
            if (shooterObject != null) ownerId = shooterObject.OwnerClientId;
            SpriteOutline.Add(sprite, NetPlayer.ColorOf(ownerId), false, 0.018f);
            maxRange = range;
            baseDamage = dmgBase;
            damagePerDollar = dmgPerDollar;
            start = transform.position;
            sprite.sprite = cards.Get(cardValue);
            GetComponent<Rigidbody2D>().linearVelocity = velocity;
            speed = velocity.magnitude;
            InFlight[id] = this;
        }

        /// <summary>Server told everyone this card has landed.</summary>
        public static void Remove(uint throwId)
        {
            if (InFlight.TryGetValue(throwId, out var c) && c != null) Destroy(c.gameObject);
            InFlight.Remove(throwId);
        }

        private void OnDestroy() => InFlight.Remove(id);

        /// <summary>This player's cards still in the air (on this machine).</summary>
        public static int CountOwnedBy(ulong owner)
        {
            int n = 0;
            foreach (var c in InFlight.Values) if (c != null && !c.landed && c.ownerId == owner) n++;
            return n;
        }

        /// <summary>Server: every card of this player still in the air drops where it is (so a recall can take it).</summary>
        public static void LandAllOwnedBy(ulong owner)
        {
            foreach (var c in new List<ThrownCard>(InFlight.Values))
                if (c != null && !c.landed && c.ownerId == owner) c.Land(null);
        }

        private void Update()
        {
            if (landed || Vector2.Distance(start, transform.position) < maxRange) return;
            Land(null);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (landed) return;
            if (!bounced && owner != null && other.transform.IsChildOf(owner)) return;
            if (CenterMirror.IsMirror(other)) { Bounce(other.GetComponent<CenterMirror>()); return; }

            var health = other.GetComponentInParent<Health>();
            if (health != null)
            {
                if (!Authority || health.IsDead || health.Untargetable) return; // only the server resolves hits
                Vector2 dir = ((Vector2)other.transform.position - (Vector2)transform.position).normalized;
                health.TakeDamage(CardValues.Damage(value, baseDamage, damagePerDollar), dir, AttackerId());
                Land(other.transform);
            }
            else if (!other.isTrigger)
            {
                Land(null); // wall
            }
        }

        // The center mirror: the card flies off the way a ball would, with whatever range it had left
        private void Bounce(CenterMirror mirror)
        {
            var rb = GetComponent<Rigidbody2D>();
            Vector2 pos = rb.position;
            Vector2 n = mirror.NormalAt(pos);
            Vector2 v = rb.linearVelocity;
            if (Vector2.Dot(v, n) >= 0f) return; // already flying away from it
            v = Vector2.Reflect(v, n);
            var b = mirror.Bounds;
            pos = Mathf.Abs(n.x) > 0.5f ? new Vector2(b.center.x + n.x * (b.extents.x + 0.2f), pos.y) : new Vector2(pos.x, b.center.y + n.y * (b.extents.y + 0.2f));

            maxRange = Mathf.Max(0.1f, maxRange - Vector2.Distance(start, pos));
            start = pos;
            bounced = true;
            transform.position = pos;
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90f);
            rb.position = pos;
            rb.linearVelocity = v;
            CenterMirror.BounceFx(pos);
        }

        private ulong AttackerId()
        {
            var no = owner != null ? owner.GetComponent<NetworkObject>() : null;
            return no != null ? no.OwnerClientId : Health.NoAttacker;
        }

        private void Land(Transform enemy)
        {
            landed = true;
            if (Authority)
            {
                var world = CardWorld.Instance;
                world.Add(value, transform.position, ownerId);
                if (enemy != null && !deflected && !(thrower != null && enemy.IsChildOf(thrower))) // a knocked-back card, or one that came back to its thrower, does not multiply
                    for (int i = 0; i < extraCardsOnHit; i++)
                        world.Add(value, (Vector2)enemy.position + Random.insideUnitCircle.normalized * Random.Range(0.3f, duplicateScatter), ownerId);
                BagThrower.AnnounceLanded(id); // tell everyone else's copy to go away
            }
            Destroy(gameObject);
        }
    }
}
