using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    public struct TileData : INetworkSerializable, IEquatable<TileData>
    {
        public const byte Field = 0, Track = 1;
        public const byte Normal = 0, Warning = 1, Burning = 2, Exploding = 3;

        public short x, y;
        public byte kind, state;
        public ulong owner;

        public Vector2Int Cell => new Vector2Int(x, y);

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref x); s.SerializeValue(ref y); s.SerializeValue(ref kind); s.SerializeValue(ref state); s.SerializeValue(ref owner);
        }

        public bool Equals(TileData o) => x == o.x && y == o.y && kind == o.kind && state == o.state && owner == o.owner;
    }

    /// <summary>
    /// Marx's tiles: crop fields and train tracks on a grid of 1 by 1 cells. The server owns the list and everyone draws
    /// it, so every machine (late joiners included) sees the same tiles. Each machine works out the track pieces and the
    /// bushes (touching fields) from the list itself, and hides players who are in a bush it is not in.
    /// Tiles never block anything: they have no colliders.
    /// </summary>
    public class TileWorld : NetworkBehaviour
    {
        public static TileWorld Instance { get; private set; }

        [SerializeField] private Sprite fieldSprite;
        [SerializeField] private Sprite fieldBurning;
        [SerializeField] private Sprite fieldBurnt;
        [SerializeField] private Sprite[] flames = new Sprite[2];
        [Tooltip("One per set of neighbours: N=1, E=2, S=4, W=8.")]
        [SerializeField] private Sprite[] trackSprites = new Sprite[16];
        [SerializeField] private Sprite circle;
        [SerializeField] private Sprite ring;

        private NetworkList<TileData> list;

        // Every machine's copy, by cell, for quick questions
        private readonly Dictionary<Vector2Int, TileData> tiles = new Dictionary<Vector2Int, TileData>();
        private readonly Dictionary<Vector2Int, TileView> views = new Dictionary<Vector2Int, TileView>();
        private readonly HashSet<Vector2Int> dirty = new HashSet<Vector2Int>();
        private readonly Dictionary<Vector2Int, int> bushOf = new Dictionary<Vector2Int, int>();
        private bool bushesDirty = true;
        private float nextCrackle;
        private bool shookThisFrame;
        private int localBush = -1; // the bush this machine's player is in, or -1
        private Transform container;

        public static readonly Vector2Int[] Steps = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left }; // N E S W, as the mask bits

        private class TileView
        {
            public SpriteRenderer ground, flame;
            public bool outlined;
        }

        private void Awake()
        {
            Instance = this;
            list = new NetworkList<TileData>();
        }

        public override void OnNetworkSpawn()
        {
            list.OnListChanged += OnListChanged;
            Rebuild();
        }

        public override void OnNetworkDespawn()
        {
            list.OnListChanged -= OnListChanged;
            tiles.Clear();
            foreach (var v in views.Values) DestroyView(v);
            views.Clear();
            bushOf.Clear();
            if (NetPlayer.All != null) foreach (var p in NetPlayer.All) p.GetComponent<Concealment>()?.Set(Concealment.Bush, false);
        }

        // ---------- questions (every machine) ----------

        public static Vector2Int CellOf(Vector2 p) => new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
        public static Vector2 CenterOf(Vector2Int c) => new Vector2(c.x + 0.5f, c.y + 0.5f);

        public int Count => tiles.Count;
        public bool TryGet(Vector2Int c, out TileData t) => tiles.TryGetValue(c, out t);

        /// <summary>A track that can be ridden (not blowing up).</summary>
        public bool IsTrack(Vector2Int c) => tiles.TryGetValue(c, out var t) && t.kind == TileData.Track && t.state != TileData.Exploding;

        /// <summary>The track cells next to `c` (4 directions), into `into`. Returns how many.</summary>
        public int TrackNeighbours(Vector2Int c, List<Vector2Int> into)
        {
            into.Clear();
            foreach (var s in Steps) if (IsTrack(c + s)) into.Add(c + s);
            return into.Count;
        }

        /// <summary>An end of a line: a track with exactly one track next to it.</summary>
        public bool IsTrackEnd(Vector2Int c)
        {
            if (!IsTrack(c)) return false;
            int n = 0;
            foreach (var s in Steps) if (IsTrack(c + s)) n++;
            return n == 1;
        }

        /// <summary>Which bush a point is in (touching fields that are not burning), or -1.</summary>
        public int BushAt(Vector2 p)
        {
            if (bushesDirty) ComputeBushes();
            return bushOf.TryGetValue(CellOf(p), out int b) ? b : -1;
        }

        public int CountOwned(ulong owner)
        {
            int n = 0;
            foreach (var t in tiles.Values) if (t.owner == owner) n++;
            return n;
        }

        public int CountOwned(ulong owner, byte kind)
        {
            int n = 0;
            foreach (var t in tiles.Values) if (t.owner == owner && t.kind == kind) n++;
            return n;
        }

        /// <summary>The cells of one owner's tiles of a kind (and, optionally, a state).</summary>
        public void Owned(ulong owner, byte kind, List<Vector2Int> into, int state = -1)
        {
            into.Clear();
            foreach (var t in tiles.Values)
                if (t.owner == owner && t.kind == kind && (state < 0 || t.state == state)) into.Add(t.Cell);
        }

        // ---------- server ----------

        /// <summary>Server: lay a tile, unless the cell is taken, outside the arena, in a wall or on a standing mountain,
        /// or (for a track) it would close a loop. Returns true if it was laid.</summary>
        public bool TryLay(Vector2Int c, byte kind, ulong owner)
        {
            if (!IsServer || tiles.ContainsKey(c) || !CanBuildOn(c)) return false;
            if (kind == TileData.Track && ClosesLoop(c)) return false;
            var t = new TileData { x = (short)c.x, y = (short)c.y, kind = kind, state = TileData.Normal, owner = owner };
            tiles[c] = t; // at once, so a second try in the same frame sees it
            list.Add(t);
            return true;
        }

        private static readonly Collider2D[] hits = new Collider2D[8];

        private static bool CanBuildOn(Vector2Int c)
        {
            if (Arena.Instance != null && !Arena.Instance.ContainsCell(c)) return false;
            if (ZamzamWells.CoversCell(c)) return false;
            Vector2 center = CenterOf(c);
            foreach (var m in Mountain.All)
                if (m.Standing && CellTouchesCircle(c, m.Center, m.Radius)) return false;
            int n = Physics2D.OverlapBox(center, new Vector2(0.8f, 0.8f), 0f, ContactFilter2D.noFilter, hits);
            for (int i = 0; i < n; i++)
                if (!hits[i].isTrigger && hits[i].attachedRigidbody == null) return false; // a wall (players and dummies have bodies)
            return true;
        }

        private static bool CellTouchesCircle(Vector2Int c, Vector2 center, float radius)
        {
            float nx = Mathf.Clamp(center.x, c.x, c.x + 1), ny = Mathf.Clamp(center.y, c.y, c.y + 1);
            return (new Vector2(nx, ny) - center).sqrMagnitude < radius * radius;
        }

        private readonly List<Vector2Int> loopNeighbours = new List<Vector2Int>();
        private readonly HashSet<Vector2Int> reach = new HashSet<Vector2Int>();
        private readonly Queue<Vector2Int> frontier = new Queue<Vector2Int>();

        // A new track joins the lines next to it. If two of them are already one line, it would close a loop.
        private bool ClosesLoop(Vector2Int c)
        {
            loopNeighbours.Clear();
            foreach (var s in Steps)
                if (tiles.TryGetValue(c + s, out var t) && t.kind == TileData.Track) loopNeighbours.Add(c + s);
            if (loopNeighbours.Count < 2) return false;

            reach.Clear();
            frontier.Clear();
            frontier.Enqueue(loopNeighbours[0]);
            reach.Add(loopNeighbours[0]);
            while (frontier.Count > 0)
            {
                var at = frontier.Dequeue();
                foreach (var s in Steps)
                {
                    var next = at + s;
                    if (next == c || reach.Contains(next)) continue;
                    if (!tiles.TryGetValue(next, out var t) || t.kind != TileData.Track) continue;
                    reach.Add(next);
                    frontier.Enqueue(next);
                }
            }
            for (int i = 1; i < loopNeighbours.Count; i++)
                if (reach.Contains(loopNeighbours[i])) return true;

            // The others may still share a line among themselves
            for (int i = 1; i < loopNeighbours.Count; i++)
                for (int j = i + 1; j < loopNeighbours.Count; j++)
                    if (Connected(loopNeighbours[i], loopNeighbours[j], c)) return true;
            return false;
        }

        private bool Connected(Vector2Int a, Vector2Int b, Vector2Int skip)
        {
            reach.Clear();
            frontier.Clear();
            frontier.Enqueue(a);
            reach.Add(a);
            while (frontier.Count > 0)
            {
                var at = frontier.Dequeue();
                if (at == b) return true;
                foreach (var s in Steps)
                {
                    var next = at + s;
                    if (next == skip || reach.Contains(next)) continue;
                    if (!tiles.TryGetValue(next, out var t) || t.kind != TileData.Track) continue;
                    reach.Add(next);
                    frontier.Enqueue(next);
                }
            }
            return false;
        }

        /// <summary>Server: a landing mountain crushes every tile under it.</summary>
        public void Crush(Vector2 center, float radius)
        {
            if (!IsServer) return;
            for (int i = list.Count - 1; i >= 0; i--)
                if (CellTouchesCircle(list[i].Cell, center, radius)) RemoveAtServer(i);
        }

        /// <summary>Server: one owner's tiles of a kind that are in state `from` move to state `to`.</summary>
        public void SetStateOwned(ulong owner, byte kind, byte from, byte to)
        {
            if (!IsServer) return;
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                if (t.owner != owner || t.kind != kind || t.state != from) continue;
                t.state = to;
                tiles[t.Cell] = t;
                list[i] = t;
            }
        }

        /// <summary>Server: remove one owner's tiles of a kind in a state.</summary>
        public void RemoveOwned(ulong owner, byte kind, byte state)
        {
            if (!IsServer) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var t = list[i];
                if (t.owner == owner && t.kind == kind && t.state == state) RemoveAtServer(i);
            }
        }

        /// <summary>Server: a Marx left (or became someone else), so his tiles go.</summary>
        public void RemoveOwnedBy(ulong owner)
        {
            if (!IsServer) return;
            for (int i = list.Count - 1; i >= 0; i--) if (list[i].owner == owner) RemoveAtServer(i);
        }

        /// <summary>Server: a new match starts on a bare floor.</summary>
        public void Clear()
        {
            if (!IsServer) return;
            tiles.Clear();
            list.Clear();
        }

        private void RemoveAtServer(int i)
        {
            tiles.Remove(list[i].Cell);
            list.RemoveAt(i);
        }

        // ---------- every machine: keep the copy and the visuals ----------

        private void OnListChanged(NetworkListEvent<TileData> e)
        {
            switch (e.Type)
            {
                case NetworkListEvent<TileData>.EventType.Add:
                case NetworkListEvent<TileData>.EventType.Insert:
                    tiles[e.Value.Cell] = e.Value;
                    Touch(e.Value.Cell);
                    AudioManager.Play(e.Value.kind == TileData.Track ? "tile_track" : "tile_field", CenterOf(e.Value.Cell), 0.35f, 1f, 0.12f);
                    break;
                case NetworkListEvent<TileData>.EventType.Remove:
                case NetworkListEvent<TileData>.EventType.RemoveAt:
                    OnRemoved(e.Value);
                    if (tiles.TryGetValue(e.Value.Cell, out var cur) && cur.kind == e.Value.kind && cur.owner == e.Value.owner) tiles.Remove(e.Value.Cell);
                    Touch(e.Value.Cell);
                    break;
                case NetworkListEvent<TileData>.EventType.Value:
                    tiles[e.Value.Cell] = e.Value;
                    if (e.PreviousValue.state != e.Value.state) OnStateChanged(e.Value);
                    Touch(e.Value.Cell);
                    break;
                default: // Clear or Full: rebuild from the list
                    Rebuild();
                    break;
            }
        }

        private void Rebuild()
        {
            tiles.Clear();
            foreach (var t in list) tiles[t.Cell] = t;
            foreach (var v in views.Values) DestroyView(v);
            views.Clear();
            foreach (var c in tiles.Keys) Touch(c);
        }

        private void Touch(Vector2Int c)
        {
            dirty.Add(c);
            foreach (var s in Steps) dirty.Add(c + s); // a neighbour's track piece may change
            bushesDirty = true;
        }

        private void OnStateChanged(TileData t)
        {
            Vector2 at = CenterOf(t.Cell);
            if (t.state == TileData.Exploding)
            {
                ExplosionFx.Spawn(at, 0.9f, circle, ring);
                AudioManager.Play("track_explode", at, 0.9f, 1f, 0.15f);
                var local = NetPlayer.Local;
                if (!shookThisFrame && local != null && Vector2.Distance(local.transform.position, at) < 4f && CameraRig.Instance != null)
                {
                    shookThisFrame = true;
                    CameraRig.Instance.Shake(0.35f);
                }
            }
            else if (t.state == TileData.Burning)
                AudioManager.Play("fire", at, 0.5f, 1f, 0.2f);
        }

        // A field that burned out leaves a moment of ash
        private void OnRemoved(TileData t)
        {
            if (t.kind != TileData.Field || t.state != TileData.Burning || fieldBurnt == null) return;
            var go = new GameObject("Ash", typeof(SpriteRenderer));
            go.transform.SetParent(Container, false);
            go.transform.position = CenterOf(t.Cell);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = fieldBurnt;
            sr.sortingOrder = -8;
            go.AddComponent<TileFade>().Begin(1.2f);
        }

        private Transform Container
        {
            get
            {
                if (container == null) container = new GameObject("Marx Tiles").transform;
                return container;
            }
        }

        private void Update()
        {
            shookThisFrame = false;
            if (dirty.Count > 0)
            {
                foreach (var c in dirty) Refresh(c);
                dirty.Clear();
            }
            AnimateTiles();
            UpdateBushVisibility();
        }

        private void Refresh(Vector2Int c)
        {
            bool has = tiles.TryGetValue(c, out var t);
            views.TryGetValue(c, out var v);
            if (!has || (t.kind == TileData.Track && t.state == TileData.Exploding))
            {
                if (v != null) { DestroyView(v); views.Remove(c); }
                return;
            }
            if (v == null)
            {
                v = new TileView();
                var go = new GameObject(t.kind == TileData.Track ? "Track" : "Field", typeof(SpriteRenderer));
                go.transform.SetParent(Container, false);
                go.transform.position = CenterOf(c);
                v.ground = go.GetComponent<SpriteRenderer>();
                v.ground.sortingOrder = -8; // on the floor, under walls, cards and players
                views[c] = v;
            }
            if (t.kind == TileData.Track)
            {
                int mask = 0;
                for (int i = 0; i < 4; i++) if (IsTrack(c + Steps[i])) mask |= 1 << i;
                v.ground.sprite = trackSprites[mask];
                v.ground.sortingOrder = -8;
            }
            else
            {
                v.ground.sprite = t.state == TileData.Burning ? fieldBurning : fieldSprite;
                v.ground.sortingOrder = -9; // tracks sit on top where they meet
            }
            // whose tiles they are, with several Marxes: drawn under the tile, so neighbours cover the inside edges and
            // only the outline of the whole patch shows
            if (!v.outlined)
            {
                v.outlined = true;
                SpriteOutline.Add(v.ground, NetPlayer.ColorOf(t.owner), true, 0.05f);
            }
            bool burning = t.kind == TileData.Field && t.state == TileData.Burning;
            if (burning && v.flame == null)
            {
                var f = new GameObject("Flame", typeof(SpriteRenderer));
                f.transform.SetParent(v.ground.transform, false);
                f.transform.localPosition = new Vector3(0f, 0.1f, 0f);
                v.flame = f.GetComponent<SpriteRenderer>();
                v.flame.sortingOrder = 3;
            }
            else if (!burning && v.flame != null) { Destroy(v.flame.gameObject); v.flame = null; }
        }

        private static void DestroyView(TileView v)
        {
            if (v != null && v.ground != null) Destroy(v.ground.gameObject);
        }

        // Warnings flash, flames flicker, and the fire crackles somewhere near the camera
        private void AnimateTiles()
        {
            bool flash = Mathf.Repeat(Time.time * 8f, 1f) < 0.5f;
            int frame = Mathf.FloorToInt(Time.time * 6f) & 1;
            Vector2 cam = Camera.main != null ? (Vector2)Camera.main.transform.position : Vector2.zero;
            Vector2? nearestFire = null;
            float best = float.MaxValue;
            foreach (var pair in views)
            {
                if (!tiles.TryGetValue(pair.Key, out var t)) continue;
                var v = pair.Value;
                // Warnings flash; the bush you are in turns see-through and darker, so you know you are hidden in it
                bool inMine = localBush >= 0 && t.kind == TileData.Field && bushOf.TryGetValue(pair.Key, out int b) && b == localBush;
                v.ground.color = t.state == TileData.Warning && flash ? new Color(1f, 0.55f, 0.45f)
                    : inMine ? new Color(0.62f, 0.66f, 0.58f, 0.55f) : Color.white;
                if (v.flame != null)
                {
                    v.flame.sprite = flames[(frame + pair.Key.x + pair.Key.y) & 1];
                    float d = (CenterOf(pair.Key) - cam).sqrMagnitude;
                    if (d < best) { best = d; nearestFire = CenterOf(pair.Key); }
                }
            }
            if (nearestFire.HasValue && Time.time >= nextCrackle)
            {
                nextCrackle = Time.time + 0.45f;
                AudioManager.Play("fire", nearestFire.Value, 0.35f, 1f, 0.2f);
            }
        }

        // ---------- bushes ----------

        private readonly Queue<Vector2Int> bushFrontier = new Queue<Vector2Int>();

        // Touching fields (4 directions) are one bush. Burning fields hide nobody.
        private void ComputeBushes()
        {
            bushesDirty = false;
            bushOf.Clear();
            int next = 0;
            foreach (var t in tiles.Values)
            {
                if (!Hides(t) || bushOf.ContainsKey(t.Cell)) continue;
                int id = next++;
                bushOf[t.Cell] = id;
                bushFrontier.Enqueue(t.Cell);
                while (bushFrontier.Count > 0)
                {
                    var at = bushFrontier.Dequeue();
                    foreach (var s in Steps)
                    {
                        var n = at + s;
                        if (bushOf.ContainsKey(n) || !tiles.TryGetValue(n, out var nt) || !Hides(nt)) continue;
                        bushOf[n] = id;
                        bushFrontier.Enqueue(n);
                    }
                }
            }
        }

        private static bool Hides(TileData t) => t.kind == TileData.Field && t.state != TileData.Burning;

        // Players in a bush cannot be seen from outside it; everyone in the same bush sees each other.
        // Done for this machine's own view, before Concealment applies it in LateUpdate.
        private void UpdateBushVisibility()
        {
            var local = NetPlayer.Local;
            Health localHealth = local != null ? local.GetComponent<Health>() : null;
            bool watching = local == null || localHealth == null || localHealth.IsDead; // spectators see everyone
            int mine = watching ? -1 : BushAt(local.transform.position);
            if (mine >= 0 && localBush < 0) AudioManager.Play("tile_field", local.transform.position, 0.6f, 0.8f); // a rustle as you step in
            localBush = mine;
            foreach (var p in NetPlayer.All)
            {
                var c = p.GetComponent<Concealment>();
                if (c == null) continue;
                int b = watching ? -1 : BushAt(p.transform.position);
                c.Set(Concealment.Bush, !watching && p != local && b >= 0 && b != mine);
                c.SeeThrough = mine >= 0 && b == mine; // you, and anyone sharing your bush, drawn see-through like in a brush
            }
        }
    }

    /// <summary>Fades a sprite out, then removes it.</summary>
    public class TileFade : MonoBehaviour
    {
        private SpriteRenderer sr;
        private float life, t;

        public void Begin(float seconds) { life = seconds; sr = GetComponent<SpriteRenderer>(); }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.01f, life));
            sr.color = new Color(1f, 1f, 1f, 1f - k);
            if (k >= 1f) Destroy(gameObject);
        }
    }
}
