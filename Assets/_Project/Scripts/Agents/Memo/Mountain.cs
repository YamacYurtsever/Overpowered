using System.Collections.Generic;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Memo's mountain. It falls, lands, then stands as a solid obstacle for a while. Every machine builds its own copy
    /// from one message and times it on the server clock. While standing it blocks everyone's movement and enemy
    /// projectiles (cards land on it like a wall, bubbles and enemy verses pop on it), and it carries its owner's verses
    /// through to the other side.
    /// </summary>
    public class Mountain : MonoBehaviour
    {
        public static readonly List<Mountain> All = new List<Mountain>();

        public ulong Owner { get; private set; }
        /// <summary>Which of its caster's mountains this is (the server numbers them), so a break can name it.</summary>
        public uint Id { get; private set; }
        /// <summary>Server: hammer hits taken so far (Marx).</summary>
        private int serverHits;
        public Vector2 Center => transform.position;
        public float Radius { get; private set; }
        public bool Standing { get; private set; }

        private MountainCaster caster;
        private double landAt, endAt;
        private SpriteRenderer sprite, shadow;
        private CircleCollider2D solid;
        private bool landed, ending;
        private float baseScale;
        private Vector3 shadowSize;
        private const float FallHeight = 7f;

        public static Mountain Create(MountainCaster caster, uint id, Vector2 at, double landAt, float life, float radius, Sprite mountainSprite, Sprite circle)
        {
            var go = new GameObject("Mountain");
            go.transform.position = at;
            var m = go.AddComponent<Mountain>();
            m.Id = id;
            m.caster = caster;
            m.Owner = caster.OwnerClientId;
            m.Radius = radius;
            m.landAt = landAt;
            m.endAt = landAt + life;

            var shadowGo = new GameObject("Shadow", typeof(SpriteRenderer));
            shadowGo.transform.SetParent(go.transform, false);
            m.shadow = shadowGo.GetComponent<SpriteRenderer>();
            m.shadow.sprite = circle;
            m.shadow.color = new Color(0f, 0f, 0f, 0f);
            m.shadow.sortingOrder = 1;

            var visual = new GameObject("Visual", typeof(SpriteRenderer));
            visual.transform.SetParent(go.transform, false);
            m.sprite = visual.GetComponent<SpriteRenderer>();
            m.sprite.sprite = mountainSprite;
            m.sprite.sortingOrder = 12; // above projectiles, so a verse going in is hidden until it comes out
            m.baseScale = radius * 2.5f / Mathf.Max(0.01f, mountainSprite.bounds.size.x); // a little wider than the solid circle
            visual.transform.localScale = Vector3.one * m.baseScale;
            // whose mountain it is, with several Memos (the outline is in the sprite's own units, so undo the scale)
            SpriteOutline.Add(m.sprite, NetPlayer.ColorOf(m.Owner), true, 0.05f / Mathf.Max(0.01f, m.baseScale));
            m.shadowSize = new Vector3(radius * 2.3f, radius * 0.75f, 1f);
            shadowGo.transform.localPosition = new Vector3(0f, -radius * 0.8f, 0f);
            visual.transform.localPosition = new Vector3(0f, FallHeight, 0f);

            m.solid = go.AddComponent<CircleCollider2D>();
            m.solid.radius = radius;
            m.solid.enabled = false;
            All.Add(m);
            return m;
        }

        private void OnDestroy() => All.Remove(this);

        private double Now => Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening
            ? Unity.Netcode.NetworkManager.Singleton.ServerTime.Time : Time.timeAsDouble;

        private void Update()
        {
            double now = Now;
            if (!landed)
            {
                // Falling: the shadow grows as the mountain comes down
                float k = Mathf.Clamp01(1f - (float)(landAt - now) / 0.6f);
                sprite.transform.localPosition = new Vector3(0f, Mathf.Lerp(FallHeight, 0f, k * k), 0f);
                shadow.transform.localScale = shadowSize * Mathf.Lerp(0.3f, 1f, k);
                shadow.color = new Color(0f, 0f, 0f, 0.3f * k);
                if (now >= landAt) Land();
                return;
            }

            float left = (float)(endAt - now);
            if (left <= 0.5f && !ending) { ending = true; Standing = false; solid.enabled = false; }
            if (ending)
            {
                float a = Mathf.Clamp01(left / 0.5f);
                sprite.color = new Color(1f, 1f, 1f, a);
                shadow.color = new Color(0f, 0f, 0f, 0.3f * a);
                sprite.transform.localScale = Vector3.one * baseScale * Mathf.Lerp(0.6f, 1f, a);
                if (left <= 0f) Destroy(gameObject);
            }
        }

        private void Land()
        {
            landed = true;
            Standing = true;
            sprite.transform.localPosition = Vector3.zero;
            solid.enabled = true;
            AudioManager.Play("mountain", Center, 1f);
            if (CameraRig.Instance != null && Camera.main != null && Vector2.Distance(Camera.main.transform.position, Center) < 12f) CameraRig.Instance.Shake(0.35f);

            // Push my own player out (everyone moves their own character), and the server pushes the dummies
            var local = NetPlayer.Local;
            if (local != null) PushOut(local.GetComponent<Rigidbody2D>(), local.transform);
            if (caster != null && caster.IsServer) caster.ServerLanded(this);
        }

        /// <summary>Server (its own copy): a hammer hit. Enough of them and its caster tells everyone it breaks.</summary>
        public void ServerHit()
        {
            if (!Standing || caster == null || !caster.IsServer) return;
            caster.ServerHit(Id, ++serverHits);
        }

        private float shakeUntil, flashUntil;
        private Sprite chip;

        /// <summary>A hammer hit that did not break it yet: it cracks, shakes, flashes and sheds a few stones.</summary>
        public void ShowHit(Sprite cracked)
        {
            if (!landed || ending) return;
            if (cracked != null) sprite.sprite = cracked;
            shakeUntil = Time.time + 0.22f;
            flashUntil = Time.time + 0.08f;
            AudioManager.Play("mountain", Center, 0.55f, 1.9f, 0.1f);
            if (chip == null) chip = shadow.sprite;
            for (int i = 0; i < 6; i++)
            {
                var go = new GameObject("Stone", typeof(SpriteRenderer));
                go.transform.SetParent(SceneContainers.Fx, false);
                go.transform.position = Center + Random.insideUnitCircle * Radius * 0.7f;
                go.transform.localScale = Vector3.one * Random.Range(0.12f, 0.22f);
                var sr = go.GetComponent<SpriteRenderer>();
                sr.sprite = chip;
                sr.color = new Color(0.55f, 0.52f, 0.5f);
                sr.sortingOrder = 13;
                go.AddComponent<FlyingStone>().Begin(Random.insideUnitCircle.normalized * Random.Range(1.5f, 3f) + Vector2.up * 2f);
            }
        }

        private void LateUpdate()
        {
            if (!landed || ending) return;
            sprite.transform.localPosition = Time.time < shakeUntil ? (Vector3)(Random.insideUnitCircle * 0.08f) : Vector3.zero;
            sprite.color = Time.time < flashUntil ? new Color(1.6f, 1.6f, 1.6f) : Color.white;
        }

        /// <summary>It crumbles now: no longer solid, and it fades out quickly.</summary>
        public void Crumble()
        {
            if (!landed || ending) return;
            endAt = Now + 0.5; // the ending below takes it from here
            AudioManager.Play("mountain", Center, 1f, 1.5f);
            if (CameraRig.Instance != null && Camera.main != null && Vector2.Distance(Camera.main.transform.position, Center) < 12f) CameraRig.Instance.Shake(0.25f);
        }

        /// <summary>Moves a body that is inside the mountain to just outside its edge.</summary>
        public void PushOut(Rigidbody2D rb, Transform t)
        {
            if (rb == null) return;
            Vector2 away = rb.position - Center;
            float need = Radius + 0.45f;
            if (away.sqrMagnitude >= need * need) return;
            Vector2 dir = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.down;
            Vector2 to = Center + dir * need;
            rb.position = to;
            t.position = to;
        }

        /// <summary>A projectile owned by `owner` at this spot is stopped by a standing mountain that is not its own.</summary>
        public static bool Blocks(Vector2 pos, float radius, ulong owner)
        {
            foreach (var m in All)
                if (m.Standing && m.Owner != owner && (pos - m.Center).sqrMagnitude < (m.Radius + radius) * (m.Radius + radius)) return true;
            return false;
        }

        /// <summary>The owner's standing mountain this projectile has just reached, if any.</summary>
        public static Mountain OwnFor(Vector2 pos, float radius, ulong owner, Mountain skip = null)
        {
            foreach (var m in All)
                if (m.Standing && m != skip && m.Owner == owner && (pos - m.Center).sqrMagnitude < (m.Radius + radius) * (m.Radius + radius)) return m;
            return null;
        }

        /// <summary>Where a straight line entering at `pos` along `dir` comes out of the other side (a little past the edge).</summary>
        public Vector2 ExitPoint(Vector2 pos, Vector2 dir, float clearance)
        {
            Vector2 toCenter = Center - pos;
            float along = Vector2.Dot(toCenter, dir);          // distance to the point nearest the center
            float off2 = toCenter.sqrMagnitude - along * along; // squared distance of the line from the center
            float half = Mathf.Sqrt(Mathf.Max(0f, Radius * Radius - off2));
            return pos + dir * (along + half + clearance);
        }
    }

    /// <summary>A stone chip knocked off a mountain: flies out, falls and fades.</summary>
    public class FlyingStone : MonoBehaviour
    {
        private Vector2 velocity;
        private float born;
        private SpriteRenderer sr;

        public void Begin(Vector2 v) { velocity = v; born = Time.time; sr = GetComponent<SpriteRenderer>(); }

        private void Update()
        {
            float age = Time.time - born;
            velocity += Vector2.down * 9f * Time.deltaTime;
            transform.position += (Vector3)(velocity * Time.deltaTime);
            var c = sr.color; c.a = Mathf.Clamp01(1f - age / 0.45f); sr.color = c;
            if (age > 0.45f) Destroy(gameObject);
        }
    }
}
