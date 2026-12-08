using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Gölge's fire zone while it charges, on every machine: a rune circle burns into the ground and turns, purple fire
    /// fills it from the middle out, and flames rise around the rim. When the fill reaches the rim, it blasts.
    /// </summary>
    public class FireZoneMarker : MonoBehaviour
    {
        private const int RimFlames = 8;
        private SpriteRenderer rune, fill, glow;
        private SpriteRenderer[] flames;
        private Sprite[] flameFrames;
        private float size, radius;
        private double blastAt, start;

        public void Begin(Sprite runeSprite, Sprite circle, Sprite[] flameFrames, float radius, double blastAt)
        {
            this.radius = radius;
            size = radius * 2f;
            this.blastAt = blastAt;
            this.flameFrames = flameFrames;
            start = Now;
            fill = Layer("Fill", circle, new Color(0.55f, 0.2f, 0.9f, 0.3f), -4);
            glow = Layer("Glow", circle, new Color(0.85f, 0.6f, 1f, 0f), -3);
            glow.transform.localScale = Vector3.one * size;
            rune = Layer("Rune", runeSprite, new Color(1f, 1f, 1f, 0f), -2);
            rune.transform.localScale = Vector3.one * size / 3f; // the rune is 48 pixels at 16 per unit: 3 units across
            flames = new SpriteRenderer[RimFlames];
            for (int i = 0; i < RimFlames; i++)
            {
                float a = i * Mathf.PI * 2f / RimFlames;
                flames[i] = Layer("Flame", flameFrames != null && flameFrames.Length > 0 ? flameFrames[0] : null, new Color(1f, 1f, 1f, 0f), 7);
                flames[i].transform.localPosition = new Vector3(Mathf.Cos(a), Mathf.Sin(a) * 0.9f, 0f) * radius * 0.92f;
            }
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
            float appear = Mathf.Clamp01(t / 0.2f);

            // the rune burns in, turns, and goes white-hot right before the blast
            rune.transform.localRotation = Quaternion.Euler(0f, 0f, -Time.time * 60f);
            float hot = Mathf.Clamp01((t - 0.75f) / 0.25f);
            rune.color = Color.Lerp(new Color(1f, 1f, 1f, 0.9f * appear), new Color(1f, 0.92f, 1f, 1f), hot);
            rune.transform.localScale = Vector3.one * size / 3f * (1f + 0.04f * Mathf.Sin(Time.time * 20f) * hot);

            // fire fills it from the middle: when it reaches the rim, it blasts
            fill.transform.localScale = Vector3.one * Mathf.Lerp(0.1f, size, t * t);
            fill.color = new Color(0.55f, 0.2f, 0.9f, 0.25f + 0.2f * t);
            glow.color = new Color(0.85f, 0.6f, 1f, (0.08f + 0.06f * Mathf.Sin(Time.time * 25f)) * appear + 0.25f * hot);

            // flames rise around the rim, taller as it charges
            for (int i = 0; i < flames.Length; i++)
            {
                var f = flames[i];
                if (flameFrames != null && flameFrames.Length > 1) f.sprite = flameFrames[(Mathf.FloorToInt(Time.time * 10f) + i) % flameFrames.Length];
                float grow = Mathf.Clamp01(t * 1.4f - i * 0.04f);
                f.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 0.75f, grow) * (radius / 1.5f);
                f.color = new Color(1f, 1f, 1f, 0.9f * grow);
            }
        }
    }
}
