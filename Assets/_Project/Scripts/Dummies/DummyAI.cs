using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Shared helpers for the living training dummies (M14): what a dummy may do right now, who it can see, and the
    /// warning lines every machine draws before a dummy shoots or charges.
    /// </summary>
    public static class DummyAI
    {
        /// <summary>Server: a dummy only acts while alive, not stunned, not being pulled or pushed, and in the lobby.</summary>
        public static bool CanAct(Health health, StatusEffects status, Displacement slide) =>
            health != null && health.IsSpawned && !health.IsDead
            && (status == null || !status.IsStunned)
            && (slide == null || !slide.Sliding)
            && !MatchManager.Locked;

        /// <summary>Server: the nearest living player within range that the dummy can see (no wall in between, not hidden in a bush).</summary>
        public static Health NearestPlayer(Vector2 from, float range, bool needSight = true)
        {
            Health best = null;
            float bestSq = range * range;
            foreach (var p in NetPlayer.All)
            {
                if (p == null) continue;
                var h = p.GetComponent<Health>();
                if (h == null || h.IsDead || h.Untargetable) continue;
                var hide = p.GetComponent<Concealment>();
                if (hide != null && hide.Hidden) continue;
                float sq = ((Vector2)p.transform.position - from).sqrMagnitude;
                if (sq >= bestSq) continue;
                if (needSight && !ClearLine(from, p.transform.position)) continue;
                best = h;
                bestSq = sq;
            }
            return best;
        }

        /// <summary>True when no wall (a solid collider without a body) lies between the two points.</summary>
        public static bool ClearLine(Vector2 a, Vector2 b)
        {
            foreach (var hit in Physics2D.LinecastAll(a, b))
            {
                var c = hit.collider;
                if (c.isTrigger || c.attachedRigidbody != null) continue; // players, dummies and their bits
                return false;
            }
            return true;
        }

        /// <summary>What a dummy's own attacks may hurt: players, Gölge's other half and Ada's dogs (never other dummies).</summary>
        public static bool IsPlayerBody(Health h) => h != null && (h.GetComponent<NetPlayer>() != null || h.GetComponent<GolgeShade>() != null || h.GetComponent<AdaDog>() != null);

        // ---------- the warning line (every machine) ----------

        private static Sprite dot;

        /// <summary>A small round dot, made once in code (the dummies' shots).</summary>
        public static Sprite Dot
        {
            get
            {
                if (dot != null) return dot;
                const int n = 8;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = x - (n - 1) * 0.5f, dy = y - (n - 1) * 0.5f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        px[y * n + x] = r <= 2.2f ? Color.white : r <= 3.6f ? new Color(1f, 1f, 1f, 0.85f) : Color.clear;
                    }
                tex.SetPixels(px);
                tex.Apply();
                dot = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
                return dot;
            }
        }

        private static Sprite square;

        public static Sprite Square
        {
            get
            {
                if (square != null) return square;
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                square = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0f, 0.5f), 1);
                return square;
            }
        }

        /// <summary>
        /// Every machine: a faint lane from `from` along `dir` that fills up over `seconds`, then disappears. The dummy
        /// shoots or charges along it when it is full, so a player who watches it can step aside in time.
        /// </summary>
        public static void WarnLine(Vector2 from, Vector2 dir, float length, float width, Color color, float seconds)
        {
            var root = new GameObject("Dummy Warning");
            root.transform.SetParent(SceneContainers.Fx, false);
            root.transform.position = from;
            root.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            var lane = Part(root.transform, "Lane", new Color(color.r, color.g, color.b, 0.18f), 3);
            lane.transform.localScale = new Vector3(length, width, 1f);
            var fill = Part(root.transform, "Fill", new Color(color.r, color.g, color.b, 0.5f), 4);
            root.AddComponent<WarnLineFill>().Begin(fill.transform, lane, length, width, seconds);
        }

        private static SpriteRenderer Part(Transform parent, string name, Color color, int order)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = Square;
            sr.color = color;
            sr.sortingOrder = order;
            return sr;
        }

        // ---------- the swing wedge (every machine) ----------

        private static readonly System.Collections.Generic.Dictionary<int, Sprite> wedges = new System.Collections.Generic.Dictionary<int, Sprite>();

        /// <summary>A filled wedge of `arc` degrees pointing right, radius 1 unit, made once per angle.</summary>
        private static Sprite Wedge(float arc)
        {
            int key = Mathf.RoundToInt(arc);
            if (wedges.TryGetValue(key, out var w) && w != null) return w;
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[n * n];
            float half = key * 0.5f, r = n * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    bool inside = d <= r && Mathf.Abs(Mathf.Atan2(dy, dx) * Mathf.Rad2Deg) <= half;
                    px[y * n + x] = inside ? (d > r - 2.5f ? Color.white : new Color(1f, 1f, 1f, 0.55f)) : Color.clear;
                }
            tex.SetPixels(px);
            tex.Apply();
            w = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n * 0.5f);
            wedges[key] = w;
            return w;
        }

        /// <summary>Every machine: a quick bright wedge where a swing lands.</summary>
        public static void SwingFlash(Vector2 from, Vector2 dir, float reach, float arc, Color? color = null)
        {
            var go = new GameObject("Dummy Swing", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = from;
            go.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = Wedge(arc);
            sr.color = color ?? new Color(1f, 1f, 1f, 0.8f);
            sr.sortingOrder = 7;
            go.AddComponent<FadeAway>().Begin(reach, reach * 1.15f, 0.14f);
        }

        private class WarnLineFill : MonoBehaviour
        {
            private Transform fill;
            private SpriteRenderer lane;
            private float length, width, seconds, t;

            public void Begin(Transform fill, SpriteRenderer lane, float length, float width, float seconds)
            {
                this.fill = fill; this.lane = lane; this.length = length; this.width = width; this.seconds = Mathf.Max(0.05f, seconds);
                fill.localScale = new Vector3(0f, width, 1f);
            }

            private void Update()
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / seconds);
                fill.localScale = new Vector3(length * k, width * (0.4f + 0.6f * k), 1f);
                var c = lane.color;
                lane.color = new Color(c.r, c.g, c.b, 0.12f + 0.12f * Mathf.Sin(t * 30f) * k);
                if (t >= seconds + 0.05f) Destroy(gameObject);
            }
        }
    }
}
