using UnityEngine;

namespace Overpowered
{
    /// <summary>The purple flame on someone Gölge set on fire, drawn on every machine until its time runs out.</summary>
    public class PurpleFlame : MonoBehaviour
    {
        private SpriteRenderer sr;
        private Sprite[] frames;
        private float until;

        /// <summary>Shows the flame on `target` for `seconds` from now (0 puts it out).</summary>
        public static void Set(Transform target, float seconds, Sprite[] frames)
        {
            if (target == null) return;
            var f = target.GetComponentInChildren<PurpleFlame>(true);
            if (seconds <= 0f) { if (f != null) Destroy(f.gameObject); return; }
            if (f == null)
            {
                if (frames == null || frames.Length == 0 || frames[0] == null) return;
                var go = new GameObject("Purple Flame", typeof(SpriteRenderer), typeof(PurpleFlame));
                go.transform.SetParent(target, false);
                go.transform.localPosition = new Vector3(0f, 0.1f, 0f);
                f = go.GetComponent<PurpleFlame>();
                f.sr = go.GetComponent<SpriteRenderer>();
                f.sr.sortingOrder = 13;
                f.frames = frames;
            }
            f.until = Time.time + seconds;
        }

        /// <summary>Seconds left on `target`'s flame (0 if none).</summary>
        public static float Left(Transform target)
        {
            var f = target != null ? target.GetComponentInChildren<PurpleFlame>(true) : null;
            return f != null ? Mathf.Max(0f, f.until - Time.time) : 0f;
        }

        /// <summary>Every machine: two bodies trade their flames (Gölge switching halves).</summary>
        public static void Swap(Transform a, Transform b, Sprite[] frames)
        {
            float la = Left(a), lb = Left(b);
            Set(a, lb, frames);
            Set(b, la, frames);
        }

        private void Update()
        {
            if (Time.time >= until) { Destroy(gameObject); return; }
            int i = Mathf.FloorToInt(Time.time * 8f) % frames.Length;
            sr.sprite = frames[i] != null ? frames[i] : frames[0];
            sr.color = new Color(1f, 1f, 1f, 0.85f);
        }
    }
}
