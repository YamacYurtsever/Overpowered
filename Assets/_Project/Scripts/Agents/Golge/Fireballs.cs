using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Gölge's Primary (left click, hold): purple fireballs toward the mouse. A fireball sets its target on fire; one
    /// that hits someone already burning does extra damage and slows them. They fly straight, bounce off the center
    /// mirror, stop at walls and at other players' mountains, and Arda's driver can knock them back. Every machine draws
    /// them from one launch message; the server alone decides hits. Each of his halves has its own cooldown.
    /// </summary>
    public class Fireballs : NetworkBehaviour, ISkillCooldown, IResetCooldown, IHalfCooldown, IMatchReset
    {
        [SerializeField] private Sprite fireballSprite;
        [SerializeField] private float cooldown = 1f;
        [SerializeField] private float speed = 10f;
        [SerializeField] private float range = 9f;
        [SerializeField] private float radius = 0.25f;
        [SerializeField] private float damage = 10f;
        [Header("On a burning target")]
        [SerializeField] private float burningBonus = 6f;
        [Range(0f, 1f)] [SerializeField] private float slowFactor = 0.75f;
        [SerializeField] private float slowSeconds = 1f;

        private class Ball
        {
            public int id;
            public float speed, range;
            public ProjectilePath path;
            public int bouncesShown;
            public double born;
            public Transform view;
            public bool gone, deflected;
            public float checkedTo;        // server: how far along its route hits were checked (so a slow frame cannot skip a target)
            public ulong owner;
            public Health self, otherSelf; // never hits these until it bounces
            public float Traveled(float age) => speed * Mathf.Max(0f, age);
            public Vector2 At(float age) => path.PointAt(Traveled(age));
            public Vector2 Heading(float age) => path.DirAt(Traveled(age));
            public bool Done(float age) => speed * age >= path.Length;
        }

        public static readonly List<Fireballs> All = new List<Fireballs>();

        private readonly Dictionary<int, Ball> balls = new Dictionary<int, Ball>();
        private readonly List<Ball> snapshot = new List<Ball>();
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private int nextId;
        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private GolgeBurn burn;
        private Split split;
        private float nextShot, otherNextShot, serverNextShot, serverOtherNextShot;

        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, nextShot - Time.time);
        public float Damage => damage;
        public float BurningBonus => burningBonus;
        public float SlowFactor => slowFactor;
        public float SlowSeconds => slowSeconds;
        public float Range => range;
        public double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            burn = GetComponent<GolgeBurn>();
            split = GetComponent<Split>();
        }

        public override void OnNetworkSpawn() => All.Add(this);

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            foreach (var b in balls.Values) if (b.view != null) Destroy(b.view.gameObject);
            balls.Clear();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (split == null || !split.Splitting);

        // ---------- owner: hold to shoot ----------

        private void Update()
        {
            if (IsOwner && IsSpawned && Mouse.current != null && Mouse.current.leftButton.isPressed && Time.time >= nextShot && CanAct && !InputGate.Blocked)
            {
                nextShot = Time.time + cooldown;
                ShootRpc(aim.AimDirection, aim.WeaponPosition);
            }
            Fly();
        }

        [Rpc(SendTo.Server)]
        private void ShootRpc(Vector2 dir, Vector2 origin)
        {
            if (!CanAct || Time.time < serverNextShot - 0.08f) return;
            serverNextShot = Time.time + cooldown;
            origin = Vector2.ClampMagnitude(origin - (Vector2)transform.position, 1.5f) + (Vector2)transform.position;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            LaunchedRpc(nextId++, origin, dir, Now);
        }

        [Rpc(SendTo.Everyone)]
        private void LaunchedRpc(int id, Vector2 origin, Vector2 dir, double born)
        {
            if (balls.ContainsKey(id)) return;
            var b = new Ball { id = id, speed = speed, range = range, born = born, owner = OwnerClientId, self = health, otherSelf = split != null ? split.OtherHalfHealth : null };
            b.path = BuildPath(origin, dir, range);
            var go = new GameObject("Fireball", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Projectiles, false);
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * radius * 5f;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = fireballSprite;
            sr.sortingOrder = 6;
            b.view = go.transform;
            balls[id] = b;
            AudioManager.Play("throw", origin, 0.45f, 0.7f, 0.08f);
        }

        private ProjectilePath BuildPath(Vector2 origin, Vector2 dir, float max) =>
            ProjectilePath.Build(origin, dir, max, radius * 0.8f, c => c.GetComponent<Mountain>() != null);

        // ---------- flight, on every machine; hits on the server ----------

        private void Fly()
        {
            if (balls.Count == 0) return;
            double now = Now;
            snapshot.Clear();
            snapshot.AddRange(balls.Values);
            foreach (var b in snapshot)
            {
                if (b.view == null) continue;
                float age = (float)(now - b.born);
                Vector2 pos = b.At(age);
                Vector2 heading = b.Heading(age);
                b.view.position = pos;
                b.view.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg);
                int bounces = b.path.BouncesBehind(b.Traveled(age));
                for (; b.bouncesShown < bounces; ) CenterMirror.BounceFx(b.path.BouncePoint(++b.bouncesShown));
                if (!IsServer)
                {
                    if (b.Done(age) && age > b.path.Length / b.speed + 0.5f) Drop(b.id); // the server's removal normally comes first
                    continue;
                }
                if (b.gone) continue;
                // every point it passed since the last check, a little less than its size apart, so a slow frame cannot skip a target
                float to = Mathf.Min(b.Traveled(age), b.path.Length);
                for (float d = Mathf.Min(b.checkedTo + radius, to); !b.gone; d = Mathf.Min(d + radius, to))
                {
                    Vector2 p = b.path.PointAt(d);
                    if (Mountain.Blocks(p, radius, b.owner)) { Remove(b.id, p); break; }
                    HitCheck(b, p, b.path.DirAt(d), b.path.BouncedBy(d));
                    if (d >= to) break;
                }
                b.checkedTo = to;
                if (!b.gone && b.Done(age)) Remove(b.id, pos);
            }
        }

        private void HitCheck(Ball b, Vector2 pos, Vector2 heading, bool bounced)
        {
            overlaps.Clear();
            Physics2D.OverlapCircle(pos, radius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target.IsDead || target.Untargetable) continue;
                if (!bounced && (target == b.self || target == b.otherSelf)) continue; // after a bounce it can hurt whoever fired it
                bool wasBurning = GolgeBurn.IsBurning(target);
                target.TakeDamage(wasBurning ? damage + burningBonus : damage, heading, b.owner);
                if (wasBurning) target.GetComponent<StatusEffects>()?.Slow(slowFactor, slowSeconds);
                var burner = b.deflected ? null : burn; // a fireball knocked back by Arda still hurts but sets no one on fire
                if (burner != null) burner.Ignite(target);
                Remove(b.id, pos);
                return;
            }
        }

        // ---------- knocked back (Arda's driver) ----------

        /// <summary>Server: every live fireball for which `inArc` is true flies off along `outDir` with its range reset, now hurting for `by`.</summary>
        public int DeflectWhere(System.Func<Vector2, float, bool> inArc, System.Func<Vector2, Vector2> outDir, ulong by)
        {
            if (!IsServer) return 0;
            int n = 0;
            double now = Now;
            snapshot.Clear();
            snapshot.AddRange(balls.Values);
            foreach (var b in snapshot)
            {
                if (b.gone || b.owner == by) continue;
                float age = (float)(now - b.born);
                if (b.Done(age)) continue;
                Vector2 pos = b.At(age);
                if (!inArc(pos, radius)) continue;
                DeflectedRpc(b.id, pos, outDir(pos), now, by);
                n++;
            }
            return n;
        }

        [Rpc(SendTo.Everyone)]
        private void DeflectedRpc(int id, Vector2 pos, Vector2 dir, double born, ulong by)
        {
            if (!balls.TryGetValue(id, out var b)) return;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            b.born = born;
            b.checkedTo = 0f;
            b.path = BuildPath(pos, dir, b.range);
            b.bouncesShown = 0;
            b.owner = by;
            b.self = NetPlayer.HealthOf(by);
            b.otherSelf = null;
            b.deflected = true;
        }

        // ---------- removing ----------

        private void Remove(int id, Vector2 pos)
        {
            if (!balls.TryGetValue(id, out var b) || b.gone) return;
            b.gone = true;
            RemovedRpc(id, pos);
        }

        [Rpc(SendTo.Everyone)]
        private void RemovedRpc(int id, Vector2 pos)
        {
            Drop(id);
            var go = new GameObject("Fireball Burst", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = pos;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = fireballSprite;
            sr.sortingOrder = 7;
            go.AddComponent<FadeAway>().Begin(radius * 5f, radius * 10f, 0.18f);
        }

        private void Drop(int id)
        {
            if (!balls.TryGetValue(id, out var b)) return;
            if (b.view != null) Destroy(b.view.gameObject);
            balls.Remove(id);
        }

        public void ResetForMatch() { if (IsServer) ClearedRpc(); }

        [Rpc(SendTo.Everyone)]
        private void ClearedRpc()
        {
            foreach (var b in balls.Values) if (b.view != null) Destroy(b.view.gameObject);
            balls.Clear();
        }

        // ---------- cooldowns per half ----------

        public void ResetCooldown() { nextShot = otherNextShot = serverNextShot = serverOtherNextShot = 0f; }

        public void ReadyOtherHalf() { otherNextShot = 0f; serverOtherNextShot = 0f; }

        public void SwapOwnerHalves() => (nextShot, otherNextShot) = (otherNextShot, nextShot);
        public void SwapServerHalves() => (serverNextShot, serverOtherNextShot) = (serverOtherNextShot, serverNextShot);
    }
}
