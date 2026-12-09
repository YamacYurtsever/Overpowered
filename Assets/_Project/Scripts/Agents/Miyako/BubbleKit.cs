using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Miyako's bubbles. A bubble starts fast, slows down, rests where it stops (or against a wall), then fades.
    /// Its motion is a fixed formula of time, so every machine draws it from one launch message and no position is
    /// sent afterwards. The server alone decides hits: a bubble that touches an enemy pops and hurts them.
    /// </summary>
    public class BubbleKit : NetworkBehaviour, IMatchReset, IHudInfo
    {
        [SerializeField] private Sprite bubbleSprite;
        [SerializeField] private Sprite rimSprite;
        [SerializeField] private Sprite popSprite;
        [Tooltip("Rim color when color outlines are off (with them on, the rim is the owner's color).")]
        [SerializeField] private Color plainRim = new Color(0.47f, 0.84f, 1f);
        [SerializeField] private float radius = 0.32f;
        [SerializeField] private float damage = 10f;
        [Tooltip("Damage to enemies near a bubble that Miyako's dash pops.")]
        [SerializeField] private float burstDamage = 20f;
        [SerializeField] private float burstRadius = 1f;
        [Tooltip("Enemies a bubble touches move at this fraction of their speed...")]
        [SerializeField] private float slowFactor = 0.55f;
        [Tooltip("...for this many seconds.")]
        [SerializeField] private float slowSeconds = 1.5f;

        public class Bubble
        {
            public int id;
            public Vector2 origin, dir;
            public float speed, decel, life;
            public ProjectilePath path;  // straight, bouncing off the center mirror, until a wall or its reach
            public int bouncesShown;
            public double born;
            public Transform view;
            public SpriteRenderer sr, rim;
            public bool gone;
            public ulong owner;   // who it hurts for: Miyako, or whoever knocked it back
            public Health self;   // the one it never hits

            public float Travel(float age) => Mathf.Min(path.Length, speed / decel * (1f - Mathf.Exp(-decel * Mathf.Max(0f, age))));
            public Vector2 PositionAt(float age) => path.PointAt(Travel(age));
            public bool Bounced(float age) => path.BouncedBy(Travel(age)); // after a bounce it can hurt whoever fired it
        }

        /// <summary>Every kit in the game (for the test log).</summary>
        public static readonly List<BubbleKit> All = new List<BubbleKit>();
        public static int TotalCount { get { int n = 0; foreach (var k in All) n += k.bubbles.Count; return n; } }

        private readonly Dictionary<int, Bubble> bubbles = new Dictionary<int, Bubble>();
        private readonly List<int> scratch = new List<int>();
        private readonly List<Bubble> snapshot = new List<Bubble>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();
        private int nextId;
        private Health health;
        private NetPlayer player;

        public int Count => bubbles.Count;
        public IEnumerable<Bubble> Bubbles => bubbles.Values;
        public double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        public float Radius => radius;
        public float Damage => damage;
        public float BurstDamage => burstDamage;
        public float BurstRadius => burstRadius;
        public float SlowFactor => slowFactor;
        public float SlowSeconds => slowSeconds;

        private void Awake()
        {
            health = GetComponent<Health>();
            player = GetComponent<NetPlayer>();
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer) health.Died += ClearAll;
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (IsServer) health.Died -= ClearAll;
            foreach (var b in bubbles.Values) if (b.view != null) Destroy(b.view.gameObject);
            bubbles.Clear();
        }

        // ---------- launching (server picks ids and the start time, everyone builds the same bubble) ----------

        /// <summary>Server: one bubble.</summary>
        public void Launch(Vector2 origin, Vector2 dir, float speed, float decel, float life)
        {
            if (!IsServer) return;
            LaunchedRpc(nextId++, origin, dir, speed, decel, life, Now);
        }

        [Rpc(SendTo.Everyone)]
        private void LaunchedRpc(int id, Vector2 origin, Vector2 dir, float speed, float decel, float life, double born)
        {
            Spawn(id, origin, dir, speed, decel, life, born);
            AudioManager.Play("bubble_shoot", origin, 0.55f, 1f, 0.12f);
        }

        /// <summary>Server: a ring of bubbles in all directions. Only a seed is sent; each machine makes the same pattern.</summary>
        public void Storm(Vector2 origin, int count, float minSpeed, float maxSpeed, float decel, float life)
        {
            if (!IsServer) return;
            int first = nextId;
            nextId += count;
            StormRpc(first, count, origin, minSpeed, maxSpeed, decel, life, Now, Random.Range(1, int.MaxValue));
        }

        [Rpc(SendTo.Everyone)]
        private void StormRpc(int first, int count, Vector2 origin, float minSpeed, float maxSpeed, float decel, float life, double born, int seed)
        {
            var rng = new System.Random(seed);
            for (int i = 0; i < count; i++)
            {
                float angle = (i + (float)rng.NextDouble() * 0.6f) / count * Mathf.PI * 2f;
                float speed = Mathf.Lerp(minSpeed, maxSpeed, (float)rng.NextDouble());
                Spawn(first + i, origin, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), speed, decel, life + (float)rng.NextDouble() * 0.6f, born);
            }
            AudioManager.Play("storm", origin, 1f);
        }

        private void Spawn(int id, Vector2 origin, Vector2 dir, float speed, float decel, float life, double born)
        {
            if (bubbles.ContainsKey(id)) return;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            var b = new Bubble { id = id, origin = origin, dir = dir, speed = speed, decel = decel, life = life, born = born, owner = OwnerClientId, self = health };
            b.path = BuildPath(origin, dir, speed / decel);

            var go = new GameObject("Bubble", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Projectiles, false);
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * radius * 2.3f;
            b.view = go.transform;
            b.sr = go.GetComponent<SpriteRenderer>();
            b.sr.sprite = bubbleSprite;
            b.sr.sortingOrder = 6;
            // The rim is its own sprite so it can carry the owner's color (an outline behind would show through the see-through middle)
            var rimGo = new GameObject("Rim", typeof(SpriteRenderer));
            rimGo.transform.SetParent(go.transform, false);
            b.rim = rimGo.GetComponent<SpriteRenderer>();
            b.rim.sprite = rimSprite;
            b.rim.sortingOrder = 7;
            bubbles[id] = b;
        }

        // Where a bubble goes before it touches a wall (walls are solid colliders with no rigidbody); the center mirror bounces it
        private ProjectilePath BuildPath(Vector2 origin, Vector2 dir, float max) =>
            ProjectilePath.Build(origin, dir, max, radius * 0.8f);

        // ---------- every frame ----------

        private void Update()
        {
            if (bubbles.Count == 0) return;
            double now = Now;
            scratch.Clear();
            snapshot.Clear();
            snapshot.AddRange(bubbles.Values); // a hit pops a bubble, which removes it from the dictionary
            Color rimColor = OutlineSettings.Enabled && player != null ? player.Color : plainRim;
            foreach (var b in snapshot)
            {
                if (b.view == null) continue;
                float age = (float)(now - b.born);
                if (age >= b.life) { scratch.Add(b.id); continue; }
                Vector2 pos = b.PositionAt(age);
                b.view.position = pos;
                int bounces = b.path.BouncesBehind(b.Travel(age));
                for (; b.bouncesShown < bounces; ) CenterMirror.BounceFx(b.path.BouncePoint(++b.bouncesShown)); // every machine, on its own
                // A slow wobble while resting, and a fade at the end of its life
                float wobble = 1f + 0.05f * Mathf.Sin((float)now * 6f + b.id);
                b.view.localScale = Vector3.one * radius * 2.3f * wobble;
                float fade = Mathf.Clamp01((b.life - age) / 0.4f);
                b.sr.color = new Color(1f, 1f, 1f, fade);
                b.rim.color = new Color(rimColor.r, rimColor.g, rimColor.b, fade);

                if (IsServer && !b.gone)
                {
                    if (Mountain.Blocks(pos, radius, b.owner)) Pop(b.id, false);
                    else HitCheck(b, pos);
                }
            }
            foreach (int id in scratch) Remove(id, false); // timed out: every machine does this on its own
        }

        // Server: an enemy touching the bubble pops it and takes the damage
        private void HitCheck(Bubble b, Vector2 pos)
        {
            bool bounced = b.Bounced((float)(Now - b.born)); // after a bounce it can hurt whoever fired it
            overlaps.Clear();
            Physics2D.OverlapCircle(pos, radius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || (target == b.self && !bounced) || target.IsDead || target.Untargetable) continue;
                Vector2 away = (Vector2)target.transform.position - pos;
                target.TakeDamage(damage, away.sqrMagnitude > 0.0001f ? away.normalized : b.dir, b.owner);
                SlowTarget(target, b.owner);
                Pop(b.id, false);
                return;
            }
        }

        private void SlowTarget(Health target) => SlowTarget(target, OwnerClientId);

        private void SlowTarget(Health target, ulong by)
        {
            var status = target.GetComponent<StatusEffects>();
            if (status != null && !target.IsImmuneTo(by)) status.Slow(slowFactor, slowSeconds);
        }

        // ---------- knocked back (Arda's swing) ----------

        /// <summary>Server: every live bubble for which `inArc` is true flies off along `outDir`, now hurting for `by`. Returns how many.</summary>
        public int DeflectWhere(System.Func<Vector2, float, bool> inArc, System.Func<Vector2, Vector2> outDir, ulong by)
        {
            if (!IsServer) return 0;
            int n = 0;
            double now = Now;
            snapshot.Clear();
            snapshot.AddRange(bubbles.Values);
            foreach (var b in snapshot)
            {
                if (b.gone || b.owner == by) continue;
                Vector2 pos = b.PositionAt((float)(now - b.born));
                if (!inArc(pos, radius)) continue;
                DeflectedRpc(b.id, pos, outDir(pos), now, by);
                n++;
            }
            return n;
        }

        [Rpc(SendTo.Everyone)]
        private void DeflectedRpc(int id, Vector2 pos, Vector2 dir, double born, ulong by)
        {
            if (!bubbles.TryGetValue(id, out var b)) return;
            b.origin = pos;
            b.dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            b.born = born;
            b.life = Mathf.Max(1.8f, b.life * 0.6f);
            b.path = BuildPath(pos, b.dir, b.speed / b.decel);
            b.bouncesShown = 0;
            b.owner = by;
            b.self = NetPlayer.HealthOf(by);
        }

        // ---------- popping ----------

        /// <summary>Server: pop a bubble. A burst (from the dash) also hurts enemies around it.</summary>
        public void Pop(int id, bool burst)
        {
            if (!IsServer || !bubbles.TryGetValue(id, out var b) || b.gone) return;
            b.gone = true;
            Vector2 pos = b.PositionAt((float)(Now - b.born));
            if (burst)
            {
                hitOnce.Clear();
                overlaps.Clear();
                Physics2D.OverlapCircle(pos, burstRadius, ContactFilter2D.noFilter, overlaps);
                foreach (var col in overlaps)
                {
                    var target = col.GetComponentInParent<Health>();
                    if (target == null || target == health || target.IsDead || !hitOnce.Add(target)) continue;
                    Vector2 away = (Vector2)target.transform.position - pos;
                    target.TakeDamage(burstDamage, away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up, OwnerClientId);
                    SlowTarget(target);
                }
            }
            PoppedRpc(id, pos, burst);
        }

        [Rpc(SendTo.Everyone)]
        private void PoppedRpc(int id, Vector2 pos, bool burst)
        {
            Remove(id, false);
            PopFx(pos, burst);
        }

        private void PopFx(Vector2 pos, bool burst)
        {
            var go = new GameObject("Pop", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Projectiles, false);
            go.transform.position = pos;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = popSprite;
            sr.sortingOrder = 7;
            var fx = go.AddComponent<FadeAway>();
            float size = burst ? burstRadius * 2f : radius * 2.6f;
            fx.Begin(size, size * 1.4f, burst ? 0.28f : 0.18f);
            AudioManager.Play("bubble_pop", pos, burst ? 0.9f : 0.6f, burst ? 0.85f : 1.1f, 0.15f);
        }

        private void Remove(int id, bool fx)
        {
            if (!bubbles.TryGetValue(id, out var b)) return;
            if (b.view != null) Destroy(b.view.gameObject);
            bubbles.Remove(id);
        }

        /// <summary>Server: remove all of this player's bubbles (death, a new match).</summary>
        public void ClearAll() { if (IsServer && IsSpawned) ClearedRpc(); }

        [Rpc(SendTo.Everyone)]
        private void ClearedRpc()
        {
            foreach (var b in bubbles.Values) if (b.view != null) Destroy(b.view.gameObject);
            bubbles.Clear();
        }

        public void ResetForMatch() => ClearAll();

        public string HudText
        {
            get
            {
                var dash = GetComponent<BubbleDash>();
                string dashLine = Count == 0 ? "DASH NEEDS BUBBLES" : dash != null && dash.CooldownRemaining > 0f ? $"DASH IN {dash.CooldownRemaining:0.0}" : "DASH READY";
                return $"BUBBLES {Count}\n{dashLine}";
            }
        }
    }

    /// <summary>Grows and fades a sprite, then removes it (pops, afterimages).</summary>
    public class FadeAway : MonoBehaviour
    {
        private float from, to, duration, t;
        private SpriteRenderer sr;
        private Color start;

        public void Begin(float fromSize, float toSize, float seconds)
        {
            from = fromSize; to = toSize; duration = seconds;
            sr = GetComponent<SpriteRenderer>();
            start = sr.color;
            transform.localScale = Vector3.one * from;
        }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.0001f, duration));
            transform.localScale = Vector3.one * Mathf.Lerp(from, to, k);
            sr.color = new Color(start.r, start.g, start.b, start.a * (1f - k));
            if (k >= 1f) Destroy(gameObject);
        }
    }
}
