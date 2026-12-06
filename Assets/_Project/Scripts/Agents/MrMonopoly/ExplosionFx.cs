using UnityEngine;

namespace Overpowered
{
    /// <summary>The Special's blast: a gold flash disc and an orange ring that expand to the blast radius and fade.</summary>
    public class ExplosionFx : MonoBehaviour
    {
        private SpriteRenderer disc, ring;
        private float radius, age;
        private const float Life = 0.45f;

        public static void Spawn(Vector2 position, float radius, Sprite circle, Sprite ringSprite)
        {
            var go = new GameObject("Explosion");
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = position;
            var fx = go.AddComponent<ExplosionFx>();
            fx.radius = radius;
            fx.disc = Make("Flash", go.transform, circle, new Color(1f, 0.85f, 0.3f, 0.7f), 12);
            fx.ring = Make("Ring", go.transform, ringSprite, new Color(1f, 0.5f, 0.15f, 1f), 13);
        }

        private static SpriteRenderer Make(string name, Transform parent, Sprite sprite, Color color, int order)
        {
            var g = new GameObject(name, typeof(SpriteRenderer));
            g.transform.SetParent(parent, false);
            var sr = g.GetComponent<SpriteRenderer>();
            sr.sprite = sprite; sr.color = color; sr.sortingOrder = order;
            return sr;
        }

        private void Update()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / Life);
            float grow = 1f - (1f - k) * (1f - k);          // ease out
            float d = radius * 2f;
            disc.transform.localScale = Vector3.one * (d * Mathf.Lerp(0.3f, 1f, grow));
            ring.transform.localScale = Vector3.one * (d * Mathf.Lerp(0.5f, 1f, grow));
            var dc = disc.color; dc.a = 0.7f * (1f - k) * (1f - k); disc.color = dc;
            var rc = ring.color; rc.a = 1f - k; ring.color = rc;
            if (age >= Life) Destroy(gameObject);
        }
    }
}
