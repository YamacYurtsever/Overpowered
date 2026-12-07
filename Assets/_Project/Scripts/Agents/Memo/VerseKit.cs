using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Memo's verses: small projectiles that fly straight at a fixed speed. Every machine draws them from one launch
    /// message; the server alone decides hits. A target hit enough times in a short window becomes a believer and
    /// cannot hurt Memo for a while. A verse that reaches Memo's own mountain comes out of the far side doubled, with
    /// its range reset; one that reaches anyone else's mountain is stopped.
    /// </summary>
    public class VerseKit : NetworkBehaviour, IMatchReset
    {
        [SerializeField] private Sprite verseSprite;
        [Tooltip("Verses made stronger by Fervor.")]
        [SerializeField] private Sprite redVerseSprite;
        [SerializeField] private Sprite ringSprite;
        [SerializeField] private float radius = 0.18f;
        [SerializeField] private float damage = 5f;
        [Header("Believers")]
        [SerializeField] private int hitsForBeliever = 9;
        [Tooltip("Hits further apart than this start the count again.")]
        [SerializeField] private float hitWindow = 6f;
        [SerializeField] private float believerSeconds = 2.5f;
        [Header("Through his mountain")]
        [SerializeField] private float exitSpread = 9f;
        [Tooltip("A verse can be doubled this many times (1 becomes up to 2^n).")]
        [SerializeField] private int maxGenerations = 4;

        private class Verse
        {
            public int id, gen;
            public Vector2 origin, dir;
            public float speed, range;
            public ProjectilePath path;  // flies straight, bouncing off the center mirror, until a wall or its range
            public int bouncesShown;
            public double born;
            public Transform view;
            public bool gone;
            public Mountain skip; // server: the mountain it just came out of, so it does not go straight back in
            public ulong owner;   // who it hurts for: Memo, or whoever knocked it back
            public Health self;   // the one it never hits
            public bool deflected;
            public float dmg = 1f; // damage scale: more than 1 for Fervor's red verses
            public float Traveled(float age) => speed * Mathf.Max(0f, age);
            public Vector2 At(float age) => path.PointAt(Traveled(age));
            public Vector2 Heading(float age) => path.DirAt(Traveled(age));
            public bool Done(float age) => speed * age >= path.Length;
        }

        private readonly Dictionary<int, Verse> verses = new Dictionary<int, Verse>();
        private readonly List<Verse> snapshot = new List<Verse>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly Dictionary<Health, (int count, float last)> hits = new Dictionary<Health, (int, float)>();
        private int nextId;
        private Mountain launchSkip;
        private Health health;

        public static readonly List<VerseKit> All = new List<VerseKit>();
        public int Count => verses.Count;
        /// <summary>Verses spawned on this machine since start (for tests).</summary>
        public static int Spawned;
        public float Damage => damage;
        public int HitsForBeliever => hitsForBeliever;
        public float BelieverSeconds => believerSeconds;
        public float HitWindow => hitWindow;
        public int MaxGenerations => maxGenerations;
        public double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;

        private void Awake() => health = GetComponent<Health>();

        public override void OnNetworkSpawn() => All.Add(this);

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            foreach (var v in verses.Values) if (v.view != null) Destroy(v.view.gameObject);
            verses.Clear();
        }

        // ---------- launching ----------

        /// <summary>Server: a fan of verses.</summary>
        public void Launch(Vector2 origin, Vector2 dir, int count, float spreadDegrees, float speed, float range, int gen = 0, Mountain skip = null, float damageScale = 1f)
        {
            if (!IsServer) return;
            int first = nextId;
            nextId += count;
            launchSkip = skip; // the host runs the launch message right away, so its copies pick this up
            LaunchedRpc(first, count, origin, dir, spreadDegrees, speed, range, gen, Now, damageScale);
            launchSkip = null;
        }

        [Rpc(SendTo.Everyone)]
        private void LaunchedRpc(int first, int count, Vector2 origin, Vector2 dir, float spread, float speed, float range, int gen, double born, float damageScale)
        {
            float baseAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            for (int i = 0; i < count; i++)
            {
                float a = (baseAngle + (count == 1 ? 0f : Mathf.Lerp(-spread, spread, i / (float)(count - 1)))) * Mathf.Deg2Rad;
                Spawn(first + i, origin, new Vector2(Mathf.Cos(a), Mathf.Sin(a)), speed, range, gen, born, damageScale);
            }
            AudioManager.Play("verse_shoot", origin, gen == 0 ? 0.55f : 0.35f, gen == 0 ? 1f : 1.15f, 0.08f);
        }

        private void Spawn(int id, Vector2 origin, Vector2 dir, float speed, float range, int gen, double born, float damageScale)
        {
            if (verses.ContainsKey(id)) return;
            var v = new Verse { id = id, gen = gen, origin = origin, dir = dir, speed = speed, range = range, born = born, skip = IsServer ? launchSkip : null, owner = OwnerClientId, self = health, dmg = damageScale };
            v.path = BuildPath(origin, dir, range);
            Spawned++;
            var go = new GameObject("Verse", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Projectiles, false);
            go.transform.position = origin;
            bool strong = damageScale > 1.01f && redVerseSprite != null;
            go.transform.localScale = Vector3.one * radius * (strong ? 6f : 5f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = strong ? redVerseSprite : verseSprite;
            sr.sortingOrder = 6;
            v.view = go.transform;
            verses[id] = v;
        }

        // Walls stop a verse and the center mirror bounces it; mountains are handled while it flies (his own lets it through)
        private ProjectilePath BuildPath(Vector2 origin, Vector2 dir, float max) =>
            ProjectilePath.Build(origin, dir, max, radius * 0.8f, c => c.GetComponent<Mountain>() != null);

        // ---------- flight ----------

        private void Update()
        {
            if (verses.Count == 0) return;
            double now = Now;
            snapshot.Clear();
            snapshot.AddRange(verses.Values);
            foreach (var v in snapshot)
            {
                if (v.view == null) continue;
                float age = (float)(now - v.born);
                Vector2 pos = v.At(age);
                v.view.position = pos;
                int bounces = v.path.BouncesBehind(v.Traveled(age));
                for (; v.bouncesShown < bounces; ) CenterMirror.BounceFx(v.path.BouncePoint(++v.bouncesShown)); // every machine, on its own
                if (v.Done(age)) { if (IsServer) Remove(v.id, true, pos); else if (age > v.path.Length / v.speed + 0.5f) Drop(v.id); continue; }
                if (!IsServer || v.gone) continue;

                var own = v.deflected ? null : Mountain.OwnFor(pos, radius, v.owner, v.skip);
                if (own != null) { ThroughMountain(v, own, pos, v.Heading(age)); continue; }
                if (Mountain.Blocks(pos, radius, v.owner)) { Remove(v.id, true, pos); continue; }
                HitCheck(v, pos, age);
            }
        }

        // Server: comes out of the far side doubled, each with its full range again
        private void ThroughMountain(Verse v, Mountain m, Vector2 pos, Vector2 heading)
        {
            Remove(v.id, false, pos);
            int gen = v.gen + 1;
            Vector2 exit = m.ExitPoint(pos, heading, radius + 0.1f);
            if (gen > maxGenerations) Launch(exit, heading, 1, 0f, v.speed, v.range, gen, m, v.dmg);
            else Launch(exit, heading, 2, exitSpread, v.speed, v.range, gen, m, v.dmg);
        }

        private void HitCheck(Verse v, Vector2 pos, float age)
        {
            Vector2 heading = v.Heading(age);
            bool bounced = v.path.BouncedBy(v.Traveled(age)); // after a bounce it can hurt whoever fired it
            overlaps.Clear();
            Physics2D.OverlapCircle(pos, radius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || (target == v.self && !bounced) || target.IsDead || target.Untargetable) continue;
                target.TakeDamage(damage * v.dmg, heading, v.owner);
                if (!v.deflected) CountHit(target); // a knocked-back verse makes no believers
                Remove(v.id, true, pos);
                return;
            }
        }

        // Server: when a target that is not a player (a training dummy) stops believing; it never attacks, so for it
        // believing is only the halo, and its hits pause like a player's
        private readonly System.Collections.Generic.Dictionary<Health, float> dummyBelievesUntil = new System.Collections.Generic.Dictionary<Health, float>();

        // Server: enough hits in a short time and the target cannot hurt Memo for a while
        private void CountHit(Health target)
        {
            var player = target.GetComponent<NetPlayer>();
            if (player != null ? health.IsImmuneTo(player.OwnerClientId)
                : dummyBelievesUntil.TryGetValue(target, out float until) && Time.time < until) return; // already believing: hits only count again after
            float now = Time.time;
            int count = hits.TryGetValue(target, out var h) && now - h.last <= hitWindow ? h.count + 1 : 1;
            if (count >= hitsForBeliever)
            {
                hits.Remove(target);
                if (player != null) health.GrantImmunity(player.OwnerClientId, believerSeconds);
                else dummyBelievesUntil[target] = Time.time + believerSeconds;
                BelieverRpc(target.NetworkObject, believerSeconds);
                return;
            }
            hits[target] = (count, now);
            ProgressRpc(target.NetworkObject, count, hitsForBeliever, hitWindow);
        }

        // Everyone sees the build-up: pips over the target's head, emptied when the window runs out
        [Rpc(SendTo.Everyone)]
        private void ProgressRpc(NetworkObjectReference target, int count, int max, float window)
        {
            if (target.TryGet(out var obj)) FaithHalo.Progress(obj.transform, count, max, window);
        }

        [Rpc(SendTo.Everyone)]
        private void BelieverRpc(NetworkObjectReference target, float seconds)
        {
            if (!target.TryGet(out var obj)) return;
            FaithHalo.Believe(obj.transform, hitsForBeliever, seconds);
            AudioManager.Play("believer", obj.transform.position, 0.9f);
        }

        // ---------- knocked back (Arda's swing) ----------

        /// <summary>Server: every live verse for which `inArc` is true flies off along `outDir` with its range reset, now hurting for `by`.</summary>
        public int DeflectWhere(System.Func<Vector2, float, bool> inArc, System.Func<Vector2, Vector2> outDir, ulong by)
        {
            if (!IsServer) return 0;
            int n = 0;
            double now = Now;
            snapshot.Clear();
            snapshot.AddRange(verses.Values);
            foreach (var v in snapshot)
            {
                if (v.gone || v.owner == by) continue;
                float age = (float)(now - v.born);
                if (v.Done(age)) continue;
                Vector2 pos = v.At(age);
                if (!inArc(pos, radius)) continue;
                DeflectedRpc(v.id, pos, outDir(pos), now, by);
                n++;
            }
            return n;
        }

        [Rpc(SendTo.Everyone)]
        private void DeflectedRpc(int id, Vector2 pos, Vector2 dir, double born, ulong by)
        {
            if (!verses.TryGetValue(id, out var v)) return;
            v.origin = pos;
            v.dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            v.born = born;
            v.path = BuildPath(pos, v.dir, v.range);
            v.bouncesShown = 0;
            v.skip = null;
            v.owner = by;
            v.self = NetPlayer.HealthOf(by);
            v.deflected = true;
        }

        // ---------- removing ----------

        private void Remove(int id, bool fx, Vector2 pos)
        {
            if (!verses.TryGetValue(id, out var v) || v.gone) return;
            v.gone = true;
            RemovedRpc(id, fx, pos);
        }

        [Rpc(SendTo.Everyone)]
        private void RemovedRpc(int id, bool fx, Vector2 pos)
        {
            Drop(id);
            if (!fx) return;
            var go = new GameObject("Verse Fade", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = pos;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = verseSprite;
            sr.sortingOrder = 7;
            go.AddComponent<FadeAway>().Begin(radius * 5f, radius * 9f, 0.15f);
        }

        private void Drop(int id)
        {
            if (!verses.TryGetValue(id, out var v)) return;
            if (v.view != null) Destroy(v.view.gameObject);
            verses.Remove(id);
        }

        public void ResetForMatch()
        {
            hits.Clear();
            dummyBelievesUntil.Clear();
            if (IsServer) ClearedRpc();
        }

        [Rpc(SendTo.Everyone)]
        private void ClearedRpc()
        {
            foreach (var v in verses.Values) if (v.view != null) Destroy(v.view.gameObject);
            verses.Clear();
        }
    }

    /// <summary>
    /// A halo over a player's head, in as many pieces as hits needed. Each of Memo's hits lights one piece; if the
    /// window runs out it goes dark again. When every piece is lit the halo closes into a full ring and glows: they
    /// believe, and cannot hurt Memo until it fades.
    /// </summary>
    public class FaithHalo : MonoBehaviour
    {
        private const int W = 26, H = 11;
        private const float Ppu = 32f;
        private static readonly Color Lit = new Color(1f, 0.86f, 0.4f);
        private static readonly Color Dark = new Color(0.14f, 0.12f, 0.08f, 0.75f);
        private static readonly Dictionary<int, Sprite[]> pieceCache = new Dictionary<int, Sprite[]>();
        private static Sprite fullRing;

        private SpriteRenderer[] pieces;
        private SpriteRenderer full, glow;
        private int count;
        private float until, believedAt;
        private bool believer;

        /// <summary>Lights `count` of `max` pieces; they go dark after `window` seconds without another hit.</summary>
        public static void Progress(Transform target, int count, int max, float window)
        {
            var h = Get(target, max);
            if (h.believer) return;
            h.count = count;
            h.until = Time.time + window;
            if (count >= 1 && count <= h.pieces.Length) h.pieces[count - 1].transform.localScale = Vector3.one * 1.35f; // the new piece pops
        }

        /// <summary>The halo closes and glows for `seconds`.</summary>
        public static void Believe(Transform target, int max, float seconds)
        {
            var h = Get(target, max);
            if (!h.believer) h.believedAt = Time.time;
            h.believer = true;
            h.count = max;
            h.until = Time.time + seconds;
        }

        private static FaithHalo Get(Transform target, int max)
        {
            var h = target.GetComponentInChildren<FaithHalo>();
            if (h != null && h.pieces.Length == max) return h;
            if (h != null) Destroy(h.gameObject);
            var go = new GameObject("Faith Halo", typeof(FaithHalo));
            go.transform.SetParent(target, false);
            go.transform.localPosition = new Vector3(0f, 1f, 0f);
            h = go.GetComponent<FaithHalo>();
            var sprites = Pieces(max);
            h.pieces = new SpriteRenderer[max];
            for (int i = 0; i < max; i++) h.pieces[i] = h.Layer("Piece", sprites[i], 24);
            h.glow = h.Layer("Glow", FullRing(), 23);
            h.full = h.Layer("Ring", FullRing(), 25);
            h.glow.enabled = h.full.enabled = false;
            return h;
        }

        private SpriteRenderer Layer(string name, Sprite sprite, int order)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(transform, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        private void Update()
        {
            float left = until - Time.time;
            if (left <= 0f) { Destroy(gameObject); return; }
            float fade = Mathf.Clamp01(left / (believer ? 0.4f : 1f)); // fades out at the very end

            if (believer)
            {
                foreach (var p in pieces) p.enabled = false;
                full.enabled = glow.enabled = true;
                float t = Time.time - believedAt;
                float flash = Mathf.Clamp01(1f - t / 0.3f); // closes with a white flash
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 5f);
                full.color = Color.Lerp(Lit, Color.white, Mathf.Max(flash, pulse * 0.35f)) * new Color(1f, 1f, 1f, fade);
                full.transform.localScale = Vector3.one * (1f + 0.3f * flash);
                glow.color = new Color(1f, 0.9f, 0.5f, (0.25f + 0.25f * pulse) * fade);
                glow.transform.localScale = Vector3.one * (1.3f + 0.12f * pulse + 0.4f * flash);
                return;
            }

            for (int i = 0; i < pieces.Length; i++)
            {
                var c = i < count ? Lit : Dark;
                pieces[i].color = new Color(c.r, c.g, c.b, c.a * fade);
                pieces[i].transform.localScale = Vector3.Lerp(pieces[i].transform.localScale, Vector3.one, Time.deltaTime * 10f);
            }
        }

        // ---------- the halo, drawn in code: an ellipse ring, cut into pieces ----------

        private static Sprite[] Pieces(int n)
        {
            if (pieceCache.TryGetValue(n, out var cached)) return cached;
            var sprites = new Sprite[n];
            float step = 360f / n;
            for (int k = 0; k < n; k++)
            {
                int piece = k;
                sprites[k] = Draw((x, y) =>
                {
                    if (!OnRing(x, y, out float angle)) return false;
                    float from = Mathf.Repeat(angle - 180f, 360f); // pieces fill clockwise from the left
                    from = Mathf.Repeat(360f - from, 360f);
                    float inPiece = from - piece * step;
                    return inPiece >= 7f && inPiece <= step - 7f; // a small gap between pieces
                });
            }
            pieceCache[n] = sprites;
            return sprites;
        }

        private static Sprite FullRing() => fullRing != null ? fullRing : fullRing = Draw((x, y) => OnRing(x, y, out _));

        private static bool OnRing(float x, float y, out float angle)
        {
            angle = Mathf.Atan2(y / 5f, x / 12.5f) * Mathf.Rad2Deg;
            float outer = x * x / (12.5f * 12.5f) + y * y / 25f;
            float inner = x * x / 100f + y * y / (2.8f * 2.8f);
            return outer <= 1f && inner > 1f;
        }

        private static Sprite Draw(System.Func<float, float, bool> on)
        {
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    tex.SetPixel(x, y, on(x + 0.5f - W / 2f, y + 0.5f - H / 2f) ? Color.white : Color.clear);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), Ppu);
        }
    }
}
