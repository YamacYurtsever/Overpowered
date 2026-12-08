using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>The circle Gölge's fire zone marks on the ground while it charges: a faint disc and a ring closing in.</summary>
    public class FireZoneMarker : MonoBehaviour
    {
        private SpriteRenderer disc, closing;
        private float size;
        private double blastAt, start;

        public void Begin(Sprite circle, Sprite ring, float radius, double blastAt, Color color)
        {
            size = radius * 2f;
            this.blastAt = blastAt;
            start = Now;
            disc = Layer("Disc", circle, new Color(color.r, color.g, color.b, 0.22f), 1);
            disc.transform.localScale = Vector3.one * size;
            var edge = Layer("Edge", ring, new Color(color.r, color.g, color.b, 0.8f), 2);
            edge.transform.localScale = Vector3.one * size;
            closing = Layer("Closing", ring, new Color(1f, 0.85f, 1f, 0.9f), 3);
        }

        private static double Now => NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : Time.timeAsDouble;

        private SpriteRenderer Layer(string name, Sprite sprite, Color color, int order)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(transform, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            return sr;
        }

        private void Update()
        {
            double now = Now;
            if (now >= blastAt) { Destroy(gameObject); return; }
            float t = Mathf.Clamp01((float)((now - start) / Mathf.Max(0.01f, (float)(blastAt - start))));
            closing.transform.localScale = Vector3.one * Mathf.Lerp(size * 0.15f, size, t); // grows out to the edge: when it reaches it, it blasts
            float pulse = 0.18f + 0.12f * Mathf.Sin(Time.time * 18f);
            var c = disc.color;
            disc.color = new Color(c.r, c.g, c.b, pulse + 0.2f * t);
        }
    }
}
