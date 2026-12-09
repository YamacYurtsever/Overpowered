using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Ada's Primary (left click, hold): tennis balls rolled toward the cursor. A ball slows down and stops at the cursor;
    /// it bounces off walls and the center mirror, and every bounce adds to its range. Once it stops it turns red, then
    /// explodes. If it touches anyone (not her, not her dogs) before that, it explodes at once. Several can be out; her
    /// poodles run after the latest. The whole route is worked out at launch, so every machine draws it from one
    /// message; the server alone decides hits. While she is inside the big labrador, left click licks instead (AdaLab).
    /// </summary>
    public class AdaBalls : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset, ISkillIcon
    {
        [SerializeField] private Sprite ballSprite;
        [SerializeField] private Sprite redSprite;
        [SerializeField] private Sprite circle;
        [SerializeField] private Sprite ring;
        [SerializeField] private float cooldown = 0.8f;
        [SerializeField] private float range = 8f;
        [Tooltip("Every wall bounce lets it roll this much farther.")]
        [SerializeField] private float bounceBonus = 2f;
        [SerializeField] private int maxBounces = 4;
        [Tooltip("How fast it leaves her hand; it slows evenly to a stop.")]
        [SerializeField] private float startSpeed = 14f;
        [Tooltip("Red for this long after it stops, then it explodes.")]
        [SerializeField] private float fuse = 0.5f;
        [SerializeField] private float radius = 0.22f;
        [SerializeField] private float blastRadius = 1.5f;
        [SerializeField] private float damage = 15f;

        private class Leg { public Vector2 from, dir; public float start, length; public bool mirrored; }   // mirrored: it has bounced off the center mirror by now

        private class Ball
        {
            public List<Leg> legs;
            public float length, rollTime;
            public double born;
            public int bouncesShown;
            public Transform view;
            public SpriteRenderer sr;
            public float checkedTo;
            public bool gone;
            public float Traveled(float age)
            {
                if (age >= rollTime) return length;
                float k = 1f - Mathf.Max(0f, age) / rollTime;
                return length * (1f - k * k); // even slowdown to a stop
            }
            public Vector2 PointAt(float d)
            {
                int i = 0;
                while (i < legs.Count - 1 && d > legs[i].start + legs[i].length) i++;
                var leg = legs[i];
                return leg.from + leg.dir * Mathf.Clamp(d - leg.start, 0f, leg.length);
            }
            public bool MirroredAt(float d)
            {
                int i = 0;
                while (i < legs.Count - 1 && d > legs[i].start + legs[i].length) i++;
                return legs[i].mirrored;
            }
            public int BouncesBehind(float d) { int n = 0; for (int i = 1; i < legs.Count; i++) if (d >= legs[i].start) n++; return n; }
        }

        private readonly Dictionary<int, Ball> balls = new Dictionary<int, Ball>();
        private readonly List<int> ids = new List<int>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();
        private int nextId, latestId = -1;
        private Vector2 latestBlast;
        private bool latestExploded;
        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private AdaLab lab;
        private AdaPoodles poodles;
        private float readyAt, serverReadyAt;

        public float CooldownDuration => lab != null && lab.Riding ? lab.LickCooldown : cooldown;
        public float CooldownRemaining => lab != null && lab.Riding ? lab.LickRemaining : Mathf.Max(0f, readyAt - Time.time);
        public Sprite Icon => lab != null && lab.Riding ? lab.LickIcon : null;
        public float Damage => damage;
        public float Range => range;
        public float BounceBonus => bounceBonus;
        public int MaxBounces => maxBounces;
        public float BlastRadius => blastRadius;
        public float Fuse => fuse;
        public double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            lab = GetComponent<AdaLab>();
            poodles = GetComponent<AdaPoodles>();
        }

        public override void OnNetworkDespawn() { foreach (var b in balls.Values) if (b.view != null) Destroy(b.view.gameObject); balls.Clear(); }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities)
                               && (lab == null || !lab.Riding) && (poodles == null || !poodles.Channeling);

        /// <summary>Server: the latest ball she threw, where it is now (or where it exploded). False if she has thrown none.</summary>
        public bool Latest(out int id, out Vector2 at, out bool exploded)
        {
            id = latestId;
            exploded = latestExploded;
            at = latestBlast;
            if (latestId < 0) return false;
            if (!exploded && balls.TryGetValue(latestId, out var b)) at = b.PointAt(b.Traveled((float)(Now - b.born)));
            return true;
        }

        // ---------- owner: hold to throw ----------

        private void Update()
        {
            if (IsOwner && IsSpawned && Mouse.current != null && Mouse.current.leftButton.isPressed && Time.time >= readyAt
                && CanAct && !InputGate.Blocked && Camera.main != null)
            {
                readyAt = Time.time + cooldown;
                ThrowRpc(aim.WeaponPosition, Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue()));
            }
            Roll();
        }

        [Rpc(SendTo.Server)]
        private void ThrowRpc(Vector2 origin, Vector2 cursor)
        {
            if (!CanAct || Time.time < serverReadyAt - 0.08f) return;
            serverReadyAt = Time.time + cooldown;
            origin = Vector2.ClampMagnitude(origin - (Vector2)transform.position, 1.5f) + (Vector2)transform.position;
            Vector2 to = cursor - origin;
            Vector2 dir = to.sqrMagnitude > 0.0001f ? to.normalized : aim.AimDirection;
            float length = Mathf.Clamp(to.magnitude, 0.5f, range);
            int id = nextId++;
            latestId = id;
            latestExploded = false;
            ThrownRpc(id, origin, dir, length, Now);
        }

        [Rpc(SendTo.Everyone)]
        private void ThrownRpc(int id, Vector2 origin, Vector2 dir, float length, double born)
        {
            if (balls.ContainsKey(id)) return;
            var b = new Ball { born = born };
            b.legs = BuildRoute(origin, dir, length, out b.length);
            b.rollTime = 2f * b.length / Mathf.Max(1f, startSpeed);
            var go = new GameObject("Tennis Ball", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Projectiles, false);
            go.transform.position = origin;
            b.sr = go.GetComponent<SpriteRenderer>();
            b.sr.sprite = ballSprite;
            b.sr.sortingOrder = 6;
            b.view = go.transform;
            balls[id] = b;
            AudioManager.Play("throw", origin, 0.35f, 1.3f, 0.1f);
        }

        // Straight legs to the cursor; off every wall (and the mirror) it bounces, with extra range for each bounce
        private List<Leg> BuildRoute(Vector2 origin, Vector2 dir, float length, out float total)
        {
            var legs = new List<Leg>();
            float traveled = 0f, remaining = length;
            bool mirrored = false;
            for (int bounces = 0; ; bounces++)
            {
                float best = remaining;
                RaycastHit2D bestHit = default;
                bool wall = false;
                foreach (var hit in Physics2D.CircleCastAll(origin, radius * 0.8f, dir, remaining))
                {
                    var c = hit.collider;
                    if (c.isTrigger || c.attachedRigidbody != null || c.GetComponent<Mountain>() != null) continue;
                    if (hit.distance >= best || hit.distance <= 0f) continue;
                    best = hit.distance;
                    bestHit = hit;
                    wall = true;
                }
                legs.Add(new Leg { from = origin, dir = dir, start = traveled, length = best, mirrored = mirrored });
                traveled += best;
                remaining -= best;
                if (!wall || bounces >= maxBounces) break;
                remaining += bounceBonus;
                if (CenterMirror.IsMirror(bestHit.collider)) mirrored = true;   // the mirror keeps its shooter: from here it can hurt her too
                Vector2 n = bestHit.normal.sqrMagnitude > 0.0001f ? bestHit.normal.normalized : -dir;
                dir = Vector2.Reflect(dir, n).normalized;
                origin = bestHit.centroid + n * 0.03f;
            }
            total = traveled;
            return legs;
        }

        // ---------- the roll, on every machine; hits on the server ----------

        private void Roll()
        {
            if (balls.Count == 0) return;
            double now = Now;
            ids.Clear();
            ids.AddRange(balls.Keys);
            foreach (int id in ids)
            {
                var b = balls[id];
                if (b.view == null) continue;
                float age = (float)(now - b.born);
                float d = b.Traveled(age);
                Vector2 pos = b.PointAt(d);
                b.view.position = pos;
                b.view.rotation = Quaternion.Euler(0f, 0f, -d * 120f); // it spins as it rolls
                int bounces = b.BouncesBehind(d);
                for (; b.bouncesShown < bounces; b.bouncesShown++) AudioManager.Play("card_land", pos, 0.3f, 1.6f, 0.1f);
                bool fusing = age >= b.rollTime;
                if (fusing) b.sr.sprite = ((int)((age - b.rollTime) * 16f) % 2 == 0) ? redSprite : ballSprite; // blinks red

                if (!IsServer)
                {
                    if (age > b.rollTime + fuse + 0.6f) Drop(id); // the server's explosion normally comes first
                    continue;
                }
                if (b.gone) continue;
                for (float x = Mathf.Min(b.checkedTo + radius, d); ; x = Mathf.Min(x + radius, d))
                {
                    Vector2 p = b.PointAt(x);
                    if (Mountain.Blocks(p, radius, OwnerClientId) || Touching(p, b.MirroredAt(x))) { Explode(id, b, p, b.MirroredAt(x)); break; }
                    if (x >= d) break;
                }
                b.checkedTo = d;
                if (!b.gone && age >= b.rollTime + fuse) Explode(id, b, pos, b.MirroredAt(d));
            }
        }

        // Her and her dogs are safe from her ball, except that a ball that came off the center mirror can hurt her too (not her dogs)
        private bool Spared(Health h, bool mirrored) => AdaDog.IsOwn(h, OwnerClientId) && !(mirrored && h.GetComponent<AdaDog>() == null);

        private bool Touching(Vector2 p, bool mirrored)
        {
            overlaps.Clear();
            Physics2D.OverlapCircle(p, radius, ContactFilter2D.noFilter, overlaps);
            foreach (var c in overlaps)
            {
                var h = c.GetComponentInParent<Health>();
                if (h != null && !h.IsDead && !h.Untargetable && !Spared(h, mirrored)) return true;
            }
            return false;
        }

        private void Explode(int id, Ball b, Vector2 at, bool mirrored)
        {
            b.gone = true;
            if (id == latestId) { latestExploded = true; latestBlast = at; }
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(at, blastRadius + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var c in overlaps)
            {
                var h = c.GetComponentInParent<Health>();
                if (h == null || h.IsDead || h.Untargetable || Spared(h, mirrored) || !hitOnce.Add(h)) continue;
                Vector2 away = (Vector2)h.transform.position - at;
                if (away.sqrMagnitude > blastRadius * blastRadius) continue;
                h.TakeDamage(damage, away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up, OwnerClientId);
            }
            ExplodedRpc(id, at);
        }

        [Rpc(SendTo.Everyone)]
        private void ExplodedRpc(int id, Vector2 at)
        {
            Drop(id);
            float dia = blastRadius * 2f;
            if (circle != null) FxPop.Spawn(at, new[] { circle }, new Color(1f, 0.95f, 0.6f, 0.85f), 8, dia * 0.6f, dia, 0.16f);
            if (ring != null) FxPop.Spawn(at, new[] { ring }, new Color(0.85f, 1f, 0.3f, 0.9f), 9, dia * 0.8f, dia * 1.4f, 0.28f);
            AudioManager.Play("explosion", at, 0.45f, 1.5f, 0.08f);
        }

        private void Drop(int id)
        {
            if (!balls.TryGetValue(id, out var b)) return;
            if (b.view != null) Destroy(b.view.gameObject);
            balls.Remove(id);
        }

        public void ResetCooldown() { readyAt = serverReadyAt = 0f; }

        public void ResetForMatch() { if (IsServer) { latestId = -1; ClearedRpc(); } }

        [Rpc(SendTo.Everyone)]
        private void ClearedRpc() { foreach (var b in balls.Values) if (b.view != null) Destroy(b.view.gameObject); balls.Clear(); }
    }
}
