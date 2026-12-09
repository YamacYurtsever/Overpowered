using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// A training dummy that shoots (M14). When a player it can see comes in range, it stops, shows a red lane toward
    /// them that fills up, then fires one slow shot along that lane: step out of the lane and it misses. Shots fly
    /// straight, bounce off the center mirror, stop at walls and mountains, pass through other dummies and hurt players
    /// only, until Arda's driver knocks one back (then it hurts anyone but him). Speed 0 makes it a standing turret.
    /// Every machine draws the shots from one launch message; the server alone decides hits, like Gölge's fireballs.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public class DummyShooter : NetworkBehaviour
    {
        [SerializeField] private float range = 6.5f;
        [Tooltip("Seconds between shots (from one shot to the start of the next wind-up).")]
        [SerializeField] private float interval = 1.8f;
        [Tooltip("How long the warning lane shows before the shot.")]
        [SerializeField] private float windup = 0.55f;
        [SerializeField] private float damage = 10f;
        [SerializeField] private float shotSpeed = 7f;
        [SerializeField] private float shotRange = 9f;
        [SerializeField] private float shotRadius = 0.2f;
        [SerializeField] private Color shotColor = new Color(1f, 0.35f, 0.25f);

        private class Shot
        {
            public float speed;
            public ProjectilePath path;
            public int bouncesShown;
            public double born;
            public Transform view;
            public bool gone, deflected;
            public float checkedTo;
            public ulong owner = Health.NoAttacker;
            public Health self;
            public float Traveled(float age) => speed * Mathf.Max(0f, age);
            public bool Done(float age) => speed * age >= path.Length;
        }

        public static readonly List<DummyShooter> All = new List<DummyShooter>();

        // Play mode starts without a domain reload here: clear what the last session left behind
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStatics() => All.Clear();

        private readonly Dictionary<int, Shot> shots = new Dictionary<int, Shot>();
        private readonly List<Shot> snapshot = new List<Shot>();
        private readonly List<int> ids = new List<int>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private int nextId;
        private Health health;
        private StatusEffects status;
        private Displacement slide;
        private DummyMover mover;
        private float nextShotAt, fireAt = -1f;
        private Vector2 aimDir;

        private double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            slide = GetComponent<Displacement>();
            mover = GetComponent<DummyMover>();
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            nextShotAt = Time.time + Random.Range(0.5f, interval); // not every shooter in step
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            foreach (var s in shots.Values) if (s.view != null) Destroy(s.view.gameObject);
            shots.Clear();
        }

        private Vector2 Muzzle(Vector2 dir) => (Vector2)transform.position + dir * 0.45f;

        // ---------- server: aim and fire ----------

        private void Update()
        {
            if (IsServer && IsSpawned) Think();
            Fly();
        }

        private void Think()
        {
            if (!DummyAI.CanAct(health, status, slide))
            {
                // a stun, a pull or death interrupts the wind-up; it tries again a little later
                if (fireAt > 0f) { fireAt = -1f; nextShotAt = Time.time + interval * 0.5f; }
                if (mover != null) mover.Hold = false;
                return;
            }
            if (fireAt > 0f)
            {
                if (Time.time < fireAt) return;
                fireAt = -1f;
                if (mover != null) mover.Hold = false;
                nextShotAt = Time.time + interval;
                LaunchedRpc(nextId++, Muzzle(aimDir), aimDir, Now);
                return;
            }
            if (Time.time < nextShotAt) return;
            var target = DummyAI.NearestPlayer(transform.position, range);
            if (target == null) { nextShotAt = Time.time + 0.2f; return; }
            Vector2 to = (Vector2)target.transform.position - (Vector2)transform.position;
            aimDir = to.sqrMagnitude > 0.0001f ? to.normalized : Vector2.right;
            fireAt = Time.time + windup;
            if (mover != null) mover.Hold = true;
            WarnRpc(Muzzle(aimDir), aimDir);
        }

        [Rpc(SendTo.Everyone)]
        private void WarnRpc(Vector2 from, Vector2 dir)
        {
            var path = BuildPath(from, dir);
            float len = Mathf.Min(path.Length, path.FirstBounceAt); // up to the wall, or the mirror it bounces off
            DummyAI.WarnLine(from, dir, len, shotRadius * 2f, shotColor, windup); // the lane is the warning: no sound, it got grating
        }

        [Rpc(SendTo.Everyone)]
        private void LaunchedRpc(int id, Vector2 origin, Vector2 dir, double born)
        {
            if (shots.ContainsKey(id)) return;
            var s = new Shot { speed = shotSpeed, born = born, self = health };
            s.path = BuildPath(origin, dir);
            var go = new GameObject("Dummy Shot", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Projectiles, false);
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * shotRadius * 2.4f;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = DummyAI.Dot;
            sr.color = shotColor;
            sr.sortingOrder = 6;
            s.view = go.transform;
            shots[id] = s;
            AudioManager.Play("throw", origin, 0.18f, 0.8f, 0.1f); // a soft whoosh
        }

        private ProjectilePath BuildPath(Vector2 origin, Vector2 dir) =>
            ProjectilePath.Build(origin, dir, shotRange, shotRadius * 0.8f, c => c.GetComponent<Mountain>() != null);

        // ---------- flight, on every machine; hits on the server ----------

        private void Fly()
        {
            if (shots.Count == 0) return;
            double now = Now;
            snapshot.Clear();
            snapshot.AddRange(shots.Values);
            ids.Clear();
            ids.AddRange(shots.Keys);
            for (int i = 0; i < snapshot.Count; i++)
            {
                var s = snapshot[i];
                int id = ids[i];
                if (s.view == null) continue;
                float age = (float)(now - s.born);
                float traveled = s.Traveled(age);
                Vector2 pos = s.path.PointAt(traveled);
                s.view.position = pos;
                int bounces = s.path.BouncesBehind(traveled);
                for (; s.bouncesShown < bounces; ) CenterMirror.BounceFx(s.path.BouncePoint(++s.bouncesShown));
                if (!IsServer)
                {
                    if (s.Done(age) && age > s.path.Length / s.speed + 0.5f) Drop(id); // the server's removal normally comes first
                    continue;
                }
                if (s.gone) continue;
                float to = Mathf.Min(traveled, s.path.Length);
                for (float d = Mathf.Min(s.checkedTo + shotRadius, to); !s.gone; d = Mathf.Min(d + shotRadius, to))
                {
                    Vector2 p = s.path.PointAt(d);
                    if (Mountain.Blocks(p, shotRadius, s.owner)) { Remove(id, s, p); break; }
                    HitCheck(id, s, p, s.path.DirAt(d), s.path.BouncedBy(d));
                    if (d >= to) break;
                }
                s.checkedTo = to;
                if (!s.gone && s.Done(age)) Remove(id, s, pos);
            }
        }

        private void HitCheck(int id, Shot s, Vector2 pos, Vector2 heading, bool bounced)
        {
            overlaps.Clear();
            Physics2D.OverlapCircle(pos, shotRadius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target.IsDead || target.Untargetable) continue;
                if (s.deflected) { if (target == s.self) continue; } // knocked back: anyone but the one who hit it
                else if (!DummyAI.IsPlayerBody(target) && !(bounced && target == s.self)) continue; // through other dummies
                target.TakeDamage(damage, heading, s.owner);
                Remove(id, s, pos);
                return;
            }
        }

        // ---------- knocked back (Arda's driver) ----------

        /// <summary>Server: every live shot for which `inArc` is true flies off along `outDir`, now hurting for `by`.</summary>
        public int DeflectWhere(System.Func<Vector2, float, bool> inArc, System.Func<Vector2, Vector2> outDir, ulong by)
        {
            if (!IsServer) return 0;
            int n = 0;
            double now = Now;
            ids.Clear();
            ids.AddRange(shots.Keys);
            foreach (int id in ids)
            {
                var s = shots[id];
                if (s.gone || s.owner == by) continue;
                float age = (float)(now - s.born);
                if (s.Done(age)) continue;
                Vector2 pos = s.path.PointAt(s.Traveled(age));
                if (!inArc(pos, shotRadius)) continue;
                DeflectedRpc(id, pos, outDir(pos), now, by);
                n++;
            }
            return n;
        }

        [Rpc(SendTo.Everyone)]
        private void DeflectedRpc(int id, Vector2 pos, Vector2 dir, double born, ulong by)
        {
            if (!shots.TryGetValue(id, out var s)) return;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            s.born = born;
            s.checkedTo = 0f;
            s.path = BuildPath(pos, dir);
            s.bouncesShown = 0;
            s.owner = by;
            s.self = NetPlayer.HealthOf(by);
            s.deflected = true;
        }

        // ---------- removing ----------

        private void Remove(int id, Shot s, Vector2 pos)
        {
            if (s.gone) return;
            s.gone = true;
            RemovedRpc(id, pos);
        }

        [Rpc(SendTo.Everyone)]
        private void RemovedRpc(int id, Vector2 pos)
        {
            Drop(id);
            var go = new GameObject("Dummy Shot Burst", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = pos;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = DummyAI.Dot;
            sr.color = shotColor;
            sr.sortingOrder = 7;
            go.AddComponent<FadeAway>().Begin(shotRadius * 2.4f, shotRadius * 5f, 0.15f);
        }

        private void Drop(int id)
        {
            if (!shots.TryGetValue(id, out var s)) return;
            if (s.view != null) Destroy(s.view.gameObject);
            shots.Remove(id);
        }
    }
}
