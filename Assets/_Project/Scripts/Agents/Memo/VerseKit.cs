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
        [SerializeField] private Sprite ringSprite;
        [SerializeField] private float radius = 0.18f;
        [SerializeField] private float damage = 5f;
        [Header("Believers")]
        [SerializeField] private int hitsForBeliever = 5;
        [Tooltip("Hits further apart than this start the count again.")]
        [SerializeField] private float hitWindow = 6f;
        [SerializeField] private float believerSeconds = 4f;
        [Header("Through his mountain")]
        [SerializeField] private float exitSpread = 9f;
        [Tooltip("A verse can be doubled this many times (1 becomes up to 2^n).")]
        [SerializeField] private int maxGenerations = 4;

        private class Verse
        {
            public int id, gen;
            public Vector2 origin, dir;
            public float speed, range, stopDist;
            public double born;
            public Transform view;
            public bool gone;
            public Vector2 At(float age) => origin + dir * Mathf.Min(stopDist, speed * Mathf.Max(0f, age));
            public bool Done(float age) => speed * age >= stopDist;
        }

        private readonly Dictionary<int, Verse> verses = new Dictionary<int, Verse>();
        private readonly List<Verse> snapshot = new List<Verse>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly Dictionary<Health, (int count, float last)> hits = new Dictionary<Health, (int, float)>();
        private int nextId;
        private Health health;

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

        public override void OnNetworkDespawn()
        {
            foreach (var v in verses.Values) if (v.view != null) Destroy(v.view.gameObject);
            verses.Clear();
        }

        // ---------- launching ----------

        /// <summary>Server: a fan of verses.</summary>
        public void Launch(Vector2 origin, Vector2 dir, int count, float spreadDegrees, float speed, float range, int gen = 0)
        {
            if (!IsServer) return;
            int first = nextId;
            nextId += count;
            LaunchedRpc(first, count, origin, dir, spreadDegrees, speed, range, gen, Now);
        }

        [Rpc(SendTo.Everyone)]
        private void LaunchedRpc(int first, int count, Vector2 origin, Vector2 dir, float spread, float speed, float range, int gen, double born)
        {
            float baseAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            for (int i = 0; i < count; i++)
            {
                float a = (baseAngle + (count == 1 ? 0f : Mathf.Lerp(-spread, spread, i / (float)(count - 1)))) * Mathf.Deg2Rad;
                Spawn(first + i, origin, new Vector2(Mathf.Cos(a), Mathf.Sin(a)), speed, range, gen, born);
            }
            AudioManager.Play("verse_shoot", origin, gen == 0 ? 0.55f : 0.35f, gen == 0 ? 1f : 1.15f, 0.08f);
        }

        private void Spawn(int id, Vector2 origin, Vector2 dir, float speed, float range, int gen, double born)
        {
            if (verses.ContainsKey(id)) return;
            var v = new Verse { id = id, gen = gen, origin = origin, dir = dir, speed = speed, range = range, born = born };
            v.stopDist = StopDistance(origin, dir, range);
            Spawned++;
            var go = new GameObject("Verse", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Projectiles, false);
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * radius * 5f;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = verseSprite;
            sr.sortingOrder = 6;
            v.view = go.transform;
            verses[id] = v;
        }

        // Walls stop a verse; mountains are handled while it flies (his own lets it through)
        private float StopDistance(Vector2 origin, Vector2 dir, float max)
        {
            float best = max;
            foreach (var hit in Physics2D.CircleCastAll(origin, radius * 0.8f, dir, max))
            {
                if (hit.collider.isTrigger || hit.collider.attachedRigidbody != null || hit.collider.GetComponent<Mountain>() != null) continue;
                best = Mathf.Min(best, hit.distance);
            }
            return best;
        }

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
                if (v.Done(age)) { if (IsServer) Remove(v.id, true, pos); else if (age > v.stopDist / v.speed + 0.5f) Drop(v.id); continue; }
                if (!IsServer || v.gone) continue;

                var own = Mountain.OwnFor(pos, radius, OwnerClientId);
                if (own != null) { ThroughMountain(v, own, pos); continue; }
                if (Mountain.Blocks(pos, radius, OwnerClientId)) { Remove(v.id, true, pos); continue; }
                HitCheck(v, pos);
            }
        }

        // Server: comes out of the far side doubled, each with its full range again
        private void ThroughMountain(Verse v, Mountain m, Vector2 pos)
        {
            Remove(v.id, false, pos);
            int gen = v.gen + 1;
            Vector2 exit = m.ExitPoint(pos, v.dir, radius + 0.1f);
            if (gen > maxGenerations) Launch(exit, v.dir, 1, 0f, v.speed, v.range, gen);
            else Launch(exit, v.dir, 2, exitSpread, v.speed, v.range, gen);
        }

        private void HitCheck(Verse v, Vector2 pos)
        {
            overlaps.Clear();
            Physics2D.OverlapCircle(pos, radius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || target.Untargetable) continue;
                target.TakeDamage(damage, v.dir, OwnerClientId);
                CountHit(target);
                Remove(v.id, true, pos);
                return;
            }
        }

        // Server: enough hits in a short time and the target cannot hurt Memo for a while (players only)
        private void CountHit(Health target)
        {
            var player = target.GetComponent<NetPlayer>();
            if (player == null) return;
            float now = Time.time;
            int count = hits.TryGetValue(target, out var h) && now - h.last <= hitWindow ? h.count + 1 : 1;
            if (count >= hitsForBeliever)
            {
                hits.Remove(target);
                health.GrantImmunity(player.OwnerClientId, believerSeconds);
                BelieverRpc(target.NetworkObject, believerSeconds);
                return;
            }
            hits[target] = (count, now);
        }

        [Rpc(SendTo.Everyone)]
        private void BelieverRpc(NetworkObjectReference target, float seconds)
        {
            if (!target.TryGet(out var obj)) return;
            BelieverMark.Show(obj.transform, ringSprite, seconds);
            AudioManager.Play("believer", obj.transform.position, 0.9f);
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
            if (IsServer) ClearedRpc();
        }

        [Rpc(SendTo.Everyone)]
        private void ClearedRpc()
        {
            foreach (var v in verses.Values) if (v.view != null) Destroy(v.view.gameObject);
            verses.Clear();
        }
    }

    /// <summary>A gold halo over a believer's head for as long as they cannot hurt Memo.</summary>
    public class BelieverMark : MonoBehaviour
    {
        private float until;
        private SpriteRenderer sr;

        public static void Show(Transform target, Sprite ring, float seconds)
        {
            var existing = target.GetComponentInChildren<BelieverMark>();
            if (existing != null) { existing.until = Time.time + seconds; return; }
            var go = new GameObject("Believer", typeof(SpriteRenderer));
            go.transform.SetParent(target, false);
            go.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            go.transform.localScale = new Vector3(0.7f, 0.25f, 1f);
            var mark = go.AddComponent<BelieverMark>();
            mark.sr = go.GetComponent<SpriteRenderer>();
            mark.sr.sprite = ring;
            mark.sr.sortingOrder = 23;
            mark.until = Time.time + seconds;
        }

        private void Update()
        {
            float left = until - Time.time;
            if (left <= 0f) { Destroy(gameObject); return; }
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 6f);
            sr.color = new Color(1f, 0.85f, 0.35f, Mathf.Clamp01(left / 0.4f) * pulse);
        }
    }
}
