using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// The fountains on the arena's rim. Standing at one heals you, and then that well rests for a while (for everyone).
    /// The server decides who heals and when; every machine draws the water and shows the rest. Each is a stone basin
    /// against the border wall, with a stream running down the wall into it (the stream stops while it rests).
    /// Nothing can be built on one and a mountain cannot land on one, and it cannot be broken.
    /// </summary>
    public class ZamzamWells : NetworkBehaviour
    {
        public static ZamzamWells Instance { get; private set; }

        [SerializeField] private Vector2[] positions = new Vector2[0];
        [SerializeField] private float healAmount = 40f;
        [SerializeField] private float cooldown = 20f;
        [Tooltip("How close you stand to use it.")]
        [SerializeField] private float useRadius = 1.5f;
        [Tooltip("The size of the fountain itself (what nothing can be built on or land on).")]
        [SerializeField] private float wellRadius = 1.5f;
        [Header("Pixel art (all the same size, drawn for the corner at the top right and flipped for the others)")]
        [SerializeField] private Sprite basinSprite;
        [SerializeField] private Sprite waterSprite;
        [SerializeField] private Sprite waterLowSprite;
        [SerializeField] private Sprite streamSpriteA;
        [SerializeField] private Sprite streamSpriteB;

        private NetworkList<double> readyAt;
        private Transform[] roots;
        private SpriteRenderer[] waterRenderers, rimRenderers, streams;

        public float HealAmount => healAmount;
        public float Cooldown => cooldown;
        public int Count => positions.Length;
        public double Now => NetworkManager != null && NetworkManager.IsListening ? NetworkManager.ServerTime.Time : Time.timeAsDouble;

        private void Awake()
        {
            Instance = this;
            readyAt = new NetworkList<double>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) { readyAt.Clear(); for (int i = 0; i < positions.Length; i++) readyAt.Add(0.0); }
            Build();
        }

        public override void OnNetworkDespawn()
        {
            Clear();
        }

        /// <summary>Server: every well is ready (a new match).</summary>
        public void ResetAll()
        {
            if (!IsServer) return;
            for (int i = 0; i < readyAt.Count; i++) readyAt[i] = 0.0;
        }

        // ---------- keeping things off the wells ----------

        /// <summary>True if the 1 by 1 grid cell touches a well.</summary>
        public static bool CoversCell(Vector2Int c)
        {
            if (Instance == null) return false;
            foreach (var p in Instance.positions)
            {
                float nx = Mathf.Clamp(p.x, c.x, c.x + 1), ny = Mathf.Clamp(p.y, c.y, c.y + 1);
                if ((new Vector2(nx, ny) - p).sqrMagnitude < Instance.wellRadius * Instance.wellRadius) return true;
            }
            return false;
        }

        /// <summary>Moves a point (something of size `radius`) away from any well it would cover.</summary>
        public static Vector2 PushOut(Vector2 at, float radius)
        {
            if (Instance == null) return at;
            foreach (var p in Instance.positions)
            {
                Vector2 off = at - p;
                float min = Instance.wellRadius + radius;
                if (off.sqrMagnitude >= min * min) continue;
                off = off.sqrMagnitude > 0.0001f ? off.normalized : Vector2.up;
                at = p + off * (min + 0.01f);
            }
            return at;
        }

        // ---------- the server: who heals ----------

        private void Update()
        {
            if (IsSpawned) Animate();
            if (!IsServer || !IsSpawned || MatchManager.Locked) return;
            double now = Now;
            for (int i = 0; i < positions.Length && i < readyAt.Count; i++)
            {
                if (now < readyAt[i]) continue;
                Health best = null;
                float bestDist = useRadius;
                foreach (var p in NetPlayer.All)
                {
                    var h = p.GetComponent<Health>();
                    if (h == null || h.IsDead || h.Untargetable || h.Current >= h.Max) continue; // do not waste it on someone at full health
                    float d = Vector2.Distance(p.transform.position, positions[i]);
                    if (d < bestDist) { bestDist = d; best = h; }
                }
                if (best == null) continue;
                best.Heal(healAmount);
                readyAt[i] = now + cooldown;
                UsedRpc(i, best.transform.position);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void UsedRpc(int index, Vector2 who)
        {
            if (index < 0 || index >= positions.Length) return;
            AudioManager.Play("pickup", positions[index], 0.7f, 0.7f, 0.05f);
            if (rimRenderers != null && index < rimRenderers.Length && rimRenderers[index] != null) splash = (index, Time.time);
        }

        // ---------- the look: pixel art, a stone basin against the wall and a stream down the wall into it ----------

        private (int index, float time) splash = (-1, -10f);

        private void Build()
        {
            Clear();
            int n = positions.Length;
            roots = new Transform[n];
            waterRenderers = new SpriteRenderer[n];
            rimRenderers = new SpriteRenderer[n];
            streams = new SpriteRenderer[n];
            for (int i = 0; i < n; i++)
            {
                var root = new GameObject("Fountain " + (i + 1)).transform;
                root.SetParent(transform, false);
                root.position = positions[i];
                roots[i] = root;
                bool flipX = positions[i].x < 0f, flipY = positions[i].y < 0f; // the art faces the top right
                rimRenderers[i] = Layer(root, "Basin", basinSprite, -4, flipX, flipY);
                waterRenderers[i] = Layer(root, "Water", waterSprite, -3, flipX, flipY);
                streams[i] = Layer(root, "Stream", streamSpriteA, -2, flipX, flipY);
            }
        }

        private static SpriteRenderer Layer(Transform parent, string name, Sprite sprite, int order, bool flipX, bool flipY)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = order;
            sr.flipX = flipX;
            sr.flipY = flipY;
            return sr;
        }

        private void Clear()
        {
            if (roots != null)
                foreach (var t in roots) if (t != null) Destroy(t.gameObject);
            roots = null; waterRenderers = null; rimRenderers = null; streams = null;
        }

        // A resting fountain is empty and has no stream; the water comes back in stages as it refills
        private void Animate()
        {
            if (roots == null || readyAt == null) return;
            double now = Now;
            for (int i = 0; i < roots.Length && i < readyAt.Count; i++)
            {
                float left = Mathf.Max(0f, (float)(readyAt[i] - now));
                float fill = cooldown <= 0f ? 1f : 1f - Mathf.Clamp01(left / cooldown);
                bool ready = left <= 0f;
                // Empty right after it is used, then a little water, then full again
                waterRenderers[i].enabled = fill >= 0.3f;
                waterRenderers[i].sprite = fill >= 0.65f ? waterSprite : waterLowSprite;
                waterRenderers[i].color = Color.white;
                float flash = splash.index == i ? Mathf.Clamp01(1f - (Time.time - splash.time) / 0.4f) : 0f;
                rimRenderers[i].color = Color.Lerp(Color.white, new Color(0.8f, 0.95f, 1f), flash);
                streams[i].enabled = ready;
                if (ready) streams[i].sprite = ((int)(Time.time * 4f) + i) % 2 == 0 ? streamSpriteA : streamSpriteB; // two frames, like a flicker
            }
        }
    }
}
