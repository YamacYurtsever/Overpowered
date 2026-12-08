using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A short effect sprite: after a delay it grows, drifts and fades out, flickering between frames if it has more
    /// than one (flames). Destroys itself at the end.
    /// </summary>
    public class FxPop : MonoBehaviour
    {
        private SpriteRenderer sr;
        private Sprite[] frames;
        private float delay, life, t;
        private float fromSize, toSize;
        private Vector3 start, drift;
        private Color color;

        public static FxPop Spawn(Vector2 at, Sprite[] frames, Color color, int order, float fromSize, float toSize, float life, float delay = 0f, Vector2 drift = default)
        {
            var go = new GameObject("Fx", typeof(SpriteRenderer), typeof(FxPop));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at;
            var p = go.GetComponent<FxPop>();
            p.sr = go.GetComponent<SpriteRenderer>();
            p.sr.sortingOrder = order;
            p.frames = frames;
            p.sr.sprite = frames != null && frames.Length > 0 ? frames[0] : null;
            p.color = color;
            p.fromSize = fromSize;
            p.toSize = toSize;
            p.life = Mathf.Max(0.01f, life);
            p.delay = delay;
            p.start = go.transform.position;
            p.drift = drift;
            p.sr.enabled = delay <= 0f;
            go.transform.localScale = Vector3.one * fromSize;
            p.sr.color = color;
            return p;
        }

        private void Update()
        {
            t += Time.deltaTime;
            if (t < delay) return;
            sr.enabled = true;
            float k = Mathf.Clamp01((t - delay) / life);
            float ease = 1f - (1f - k) * (1f - k); // fast out, slow in
            transform.localScale = Vector3.one * Mathf.Lerp(fromSize, toSize, ease);
            transform.position = start + drift * ease;
            if (frames != null && frames.Length > 1) sr.sprite = frames[Mathf.FloorToInt(t * 12f) % frames.Length];
            sr.color = new Color(color.r, color.g, color.b, color.a * (1f - k * k));
            if (k >= 1f) Destroy(gameObject);
        }
    }
}
