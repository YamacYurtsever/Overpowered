using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Ada's Special (Space): her labrador drops from the sky onto the cursor, hurting everyone where it lands and
    /// throwing them up, then stays as a big, tough dog (an AdaDog) that follows enemies and bites them, or runs after
    /// her latest ball, until it dies or its time runs out. Pressing Special while riding her mount sends the mount away.
    /// While the big labrador is out and she is close to it, Special again puts her inside it: she becomes the labrador
    /// (its look, size, health and remaining time), with left click licking (an arc that hurts and slows) and right click
    /// leaping (like McGregor's tiger). When it dies or its time runs out she comes back out with the health she had.
    /// The cooldown starts when the labrador is gone. This component also draws her mount under her (AdaMount).
    /// </summary>
    public class AdaLab : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset, ISkillAvailable
    {
        [SerializeField] private GameObject labPrefab;
        [SerializeField] private Sprite[] labIdle = new Sprite[0];
        [SerializeField] private Sprite[] labWalk = new Sprite[0];
        [SerializeField] private Sprite[] labBite = new Sprite[0];
        [Tooltip("The big labrador (her Special, and her while inside it): the same dog drawn with more pixels, at full size.")]
        [SerializeField] private Sprite[] bigIdle = new Sprite[0];
        [SerializeField] private Sprite[] bigWalk = new Sprite[0];
        [SerializeField] private Sprite[] bigBite = new Sprite[0];
        [SerializeField] private SpriteRenderer mountRenderer;
        [Tooltip("Her own frame while she rides the mount (sitting still: the dog does the running).")]
        [SerializeField] private Sprite riderFrame;
        [SerializeField] private Sprite circle;
        [SerializeField] private Sprite ring;
        [SerializeField] private Sprite lickIcon;
        [SerializeField] private Sprite leapIcon;
        [SerializeField] private float cooldown = 30f;
        [Header("The drop")]
        [SerializeField] private float castRange = 7f;
        [SerializeField] private float dropTime = 0.6f;
        [SerializeField] private float landRadius = 2f;
        [SerializeField] private float landDamage = 25f;
        [SerializeField] private float launchSeconds = 0.8f;
        [SerializeField] private float labSeconds = 12f;
        [Header("Going inside it")]
        [SerializeField] private float rideRange = 2.5f;
        [Tooltip("Size of the big labrador's art while she is inside it (1: it is drawn big already).")]
        [SerializeField] private float ridingScale = 1f;
        [Header("Inside it: left click lick")]
        [SerializeField] private float lickCooldown = 0.7f;
        [SerializeField] private float lickReach = 2f;
        [Tooltip("How far the bite carries the labrador forward, and it stays there.")]
        [SerializeField] private float lickLunge = 1.1f;
        [Tooltip("The crouch before the bite, in seconds: the dog shows its crouch pose, then the bite lands.")]
        [SerializeField] private float lickWindup = 0.18f;
        [Tooltip("The bite's width in degrees, centred on the aim.")]
        [SerializeField] private float lickArc = 80f;
        [SerializeField] private float lickDamage = 22f;
        [Header("Inside it: right click leap")]
        [SerializeField] private float leapCooldown = 4f;
        [SerializeField] private float leapRange = 6f;
        [Tooltip("How long the leap takes, in seconds: take-off to landing. Everything follows it (the hop, the shadow, the landing hit).")]
        [SerializeField] private float leapTime = 0.7f;
        [SerializeField] private float leapRadius = 1.8f;
        [SerializeField] private float leapDamage = 22f;
        [Tooltip("How high the labrador hops (world units).")]
        [SerializeField] private float hopHeight = 2f;

        private readonly NetworkVariable<bool> riding = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<bool> labOut = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<bool> dropping = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<double> ridingEndsAt = new NetworkVariable<double>(0);

        private Health health;
        private StatusEffects status;
        private PlayerController move;
        private PlayerAim aim;
        private Rigidbody2D rb;
        private CircleCollider2D col;
        private AdaMount mount;
        private AdaPoodles poodles;
        private float baseRadius;

        // server
        private AdaDog lab;
        private float savedHealth, dropAtTime, serverReadyAt, serverLickAt, serverLeapAt, serverLandAt;
        private Vector2 dropAt, serverLandPos;
        private bool serverLeaping;
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();

        // owner
        private float readyAt, lickReadyAt, leapReadyAt;
        private bool flying, frozeMove;
        private Vector2 flyFrom, flyTo;
        private float flyStart, flyTime;

        // every machine: looks
        private float hopStart = -10f, hopTime, landedAt = -10f;
        private Vector2 hopTo;
        private SpriteRenderer shadow;
        private Vector3 bodyBase, mountBase;
        private bool basesSet;
        private Vector3 lastPos;
        private float animT, lickShownAt = -10f;
        private Vector2 lungeDir = Vector2.right;
        private float windStart = -10f;               // every machine: when the crouch began
        private float biteDueAt = -1f; private Vector2 biteDir;   // server: the bite that is coiling
        private float lickRadiusVisual => Mathf.Max(0.8f, lickReach * 0.45f);
        private bool wasMoving;
        private float movingUntil, nextMoveCheck;

        public bool Riding => riding.Value;
        public bool Dropping => dropping.Value;
        public bool LabOut => labOut.Value;
        public float CooldownDuration => cooldown;
        public float CooldownRemaining => riding.Value || labOut.Value ? 0f : Mathf.Max(0f, readyAt - Time.time);
        public bool Available => !riding.Value && !dropping.Value;
        public float LickCooldown => lickCooldown;
        public float LickRemaining => Mathf.Max(0f, lickReadyAt - Time.time);
        public float LeapCooldown => leapCooldown;
        public float LeapRemaining => Mathf.Max(0f, leapReadyAt - Time.time);
        public Sprite LickIcon => lickIcon;
        public Sprite LeapIcon => leapIcon;
        public float RidingLeft => riding.Value ? Mathf.Max(0f, (float)(ridingEndsAt.Value - NetworkManager.ServerTime.Time)) : 0f;
        public float LabSeconds => labSeconds;
        public float LandDamage => landDamage;
        public float LandRadius => landRadius;
        public float CastRange => castRange;
        public float LickDamage => lickDamage;
        public float LeapDamage => leapDamage;
        public float LeapTime => leapTime;
        public float LabHealth => labPrefab != null && labPrefab.GetComponent<Health>() != null ? labPrefab.GetComponent<Health>().BaseMax : 0f;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            move = GetComponent<PlayerController>();
            aim = GetComponent<PlayerAim>();
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<CircleCollider2D>();
            mount = GetComponent<AdaMount>();
            poodles = GetComponent<AdaPoodles>();
            baseRadius = col != null ? col.radius : 0.35f;
            lastPos = transform.position;
        }

        private bool CanCast => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (poodles == null || !poodles.Channeling);

        // ---------- owner input ----------

        private void Update()
        {
            if (IsServer) ServerTick();
            if (IsServer && biteDueAt > 0f) { if (!riding.Value || health.IsDead) biteDueAt = -1f; else if (Time.time >= biteDueAt) { biteDueAt = -1f; Bite(biteDir); } }
            if (!IsOwner || !IsSpawned || InputGate.Blocked) return;
            var kb = Keyboard.current;
            var m = Mouse.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame && !riding.Value && CanCast)
            {
                if (labOut.Value) RideRpc();
                else if (!dropping.Value && Time.time >= readyAt && Camera.main != null && m != null)
                    CastRpc(Camera.main.ScreenToWorldPoint(m.position.ReadValue()));
            }
            if (!riding.Value || m == null || health.IsDead || (status != null && status.NoAbilities)) return;
            if (m.leftButton.isPressed && Time.time >= lickReadyAt && !flying)
            {
                lickReadyAt = Time.time + lickCooldown;
                LickRpc(aim.AimDirection);
            }
            if (m.rightButton.wasPressedThisFrame && Time.time >= leapReadyAt && !flying && Camera.main != null)
            {
                leapReadyAt = Time.time + leapCooldown;
                LeapRpc(Camera.main.ScreenToWorldPoint(m.position.ReadValue()));
            }
        }

        // ---------- the drop ----------

        [Rpc(SendTo.Server)]
        private void CastRpc(Vector2 cursor)
        {
            if (!CanCast || riding.Value || labOut.Value || dropping.Value || Time.time < serverReadyAt - 0.2f) return;
            mount?.Dismount();
            Vector2 from = transform.position;
            Vector2 at = from + Vector2.ClampMagnitude(cursor - from, castRange);
            if (Arena.Instance != null) at = Arena.Instance.Clamp(at, 0.6f);
            dropAt = at;
            dropAtTime = Time.time + dropTime;
            dropping.Value = true;
            DropRpc(at, dropTime);
        }

        private void ServerTick()
        {
            if (dropping.Value && Time.time >= dropAtTime) Land();
            if (labOut.Value && !riding.Value && (lab == null || !lab.IsSpawned || lab.Health.IsDead)) LabGone();
            if (riding.Value && NetworkManager.ServerTime.Time >= ridingEndsAt.Value && !serverLeaping) ComeOut();
            if (serverLeaping && Time.time >= serverLandAt) LeapLand();
        }

        private void Land()
        {
            dropping.Value = false;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(dropAt, landRadius + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var c in overlaps)
            {
                var h = c.GetComponentInParent<Health>();
                if (h == null || h.IsDead || h.Untargetable || AdaDog.IsOwn(h, OwnerClientId) || !hitOnce.Add(h)) continue;
                Vector2 away = (Vector2)h.transform.position - dropAt;
                if (away.sqrMagnitude > landRadius * landRadius) continue;
                h.TakeDamage(landDamage, away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up, OwnerClientId);
                h.GetComponent<StatusEffects>()?.Launch(launchSeconds);
            }
            LandedRpc(dropAt, landRadius, true);
            if (labPrefab == null || health.IsDead) { StartCooldown(); return; }
            var go = Instantiate(labPrefab, dropAt, Quaternion.identity);
            lab = go.GetComponent<AdaDog>();
            lab.Init(OwnerClientId);
            go.GetComponent<NetworkObject>().Spawn(true);
            lab.Expire(labSeconds);
            labOut.Value = true;
        }

        private void LabGone()
        {
            lab = null;
            labOut.Value = false;
            StartCooldown();
        }

        private void StartCooldown()
        {
            serverReadyAt = Time.time + cooldown;
            CooldownRpc();
        }

        [Rpc(SendTo.Owner)]
        private void CooldownRpc() => readyAt = Time.time + cooldown;

        // ---------- going in and coming out ----------

        [Rpc(SendTo.Server)]
        private void RideRpc()
        {
            if (riding.Value || !labOut.Value || lab == null || !lab.IsSpawned || lab.Health.IsDead || !CanCast) return;
            Vector2 at = lab.transform.position;
            if (((Vector2)transform.position - at).sqrMagnitude > rideRange * rideRange) return;
            mount?.Dismount();
            savedHealth = health.Current;
            float labMax = lab.Health.Max, labNow = lab.Health.Current, left = lab.TimeLeft;
            lab.Remove();
            lab = null;
            labOut.Value = false;
            riding.Value = true;
            ridingEndsAt.Value = NetworkManager.ServerTime.Time + Mathf.Max(0.5f, left);
            health.SetHealth(labMax, labNow);
            health.SpareLethal = (attacker, dir) => { ComeOut(); return true; };
            GetComponent<NetPlayer>()?.TeleportTo(at);
            RodeRpc(at);
        }

        // Server: she comes back out with the health she had (its time ran out, or it took a killing hit).
        // A new match brings her out at full health instead.
        private void ComeOut() => ComeOut(savedHealth);

        private void ComeOut(float healthAfter)
        {
            if (!riding.Value) return;
            riding.Value = false;
            serverLeaping = false;
            health.SpareLethal = null;
            health.SetHealth(0f, healthAfter);
            CameOutRpc(transform.position);
            StartCooldown();
        }

        // ---------- inside it: lick and leap ----------

        [Rpc(SendTo.Server)]
        private void LickRpc(Vector2 dir)
        {
            if (!riding.Value || health.IsDead || (status != null && status.NoAbilities) || Time.time < serverLickAt - 0.08f) return;
            serverLickAt = Time.time + lickCooldown + lickWindup;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            biteDir = dir;
            biteDueAt = Time.time + lickWindup;
            WindUpRpc(dir);
        }

        // Every machine: it bends down and coils before the bite
        [Rpc(SendTo.Everyone)]
        private void WindUpRpc(Vector2 dir)
        {
            windStart = Time.time;
            if (aim != null && aim.Body != null) aim.Body.flipX = dir.x < 0f;
            AudioManager.Play("slurp", transform.position, 0.35f, 0.7f, 0.05f);   // a low growl-ish rumble as it coils
        }

        // Server: the coil is over, the jaws land
        private void Bite(Vector2 dir)
        {
            Vector2 at = transform.position;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(at, lickReach + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var c in overlaps)
            {
                var h = c.GetComponentInParent<Health>();
                if (h == null || h.IsDead || h.Untargetable || AdaDog.IsOwn(h, OwnerClientId) || !hitOnce.Add(h)) continue;
                Vector2 to = (Vector2)h.transform.position - at;
                if (to.sqrMagnitude > 0.0001f && Vector2.Angle(dir, to) > lickArc * 0.5f + 10f) continue;
                if (!DummyAI.ClearLine(at, h.transform.position)) continue;
                h.TakeDamage(lickDamage, to.sqrMagnitude > 0.0001f ? to.normalized : dir, OwnerClientId);
            }
            // the lunge is real: she ends up further forward (walls stop it) and stays there
            GetComponent<Displacement>()?.Slide(at + dir * lickLunge, 0.14f);
            LickedRpc(at, dir);
        }

        [Rpc(SendTo.Server)]
        private void LeapRpc(Vector2 cursor)
        {
            if (!riding.Value || serverLeaping || health.IsDead || (status != null && status.NoAbilities) || Time.time < serverLeapAt - 0.2f) return;
            serverLeapAt = Time.time + leapCooldown;
            Vector2 from = transform.position;
            Vector2 land = from + Vector2.ClampMagnitude(cursor - from, leapRange);
            land = FreeSpot(land);
            serverLeaping = true;
            serverLandAt = Time.time + leapTime;
            serverLandPos = land;
            LeapedRpc(land, leapTime);
        }

        private void LeapLand()
        {
            serverLeaping = false;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(serverLandPos, leapRadius + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var c in overlaps)
            {
                var h = c.GetComponentInParent<Health>();
                if (h == null || h.IsDead || h.Untargetable || AdaDog.IsOwn(h, OwnerClientId) || !hitOnce.Add(h)) continue;
                Vector2 away = (Vector2)h.transform.position - serverLandPos;
                if (away.sqrMagnitude > leapRadius * leapRadius) continue;
                away = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up;
                h.TakeDamage(leapDamage, away, OwnerClientId);
                h.GetComponent<Displacement>()?.Slide((Vector2)h.transform.position + away * 0.8f, 0.12f);
            }
            LandedRpc(serverLandPos, leapRadius, false);
        }

        private Vector2 FreeSpot(Vector2 p)
        {
            const float clearance = 0.5f;
            if (Arena.Instance != null) p = Arena.Instance.Clamp(p, clearance);
            if (Free(p, clearance)) return p;
            for (float d = 0.25f; d <= 6f; d += 0.25f)
            {
                int steps = Mathf.Max(8, Mathf.CeilToInt(d * 12f));
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    Vector2 q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                    if (Arena.Instance != null && Arena.Instance.Clamp(q, clearance) != q) continue;
                    if (Free(q, clearance)) return q;
                }
            }
            return p;
        }

        private bool Free(Vector2 p, float r)
        {
            foreach (var c in Physics2D.OverlapCircleAll(p, r))
                if (!c.isTrigger && c.attachedRigidbody == null) return false;
            return true;
        }

        // Owner: the leap's flight (her own machine moves her, over whatever is below)
        private void FixedUpdate()
        {
            if (!IsOwner || !flying) return;
            float k = Mathf.Clamp01((Time.time - flyStart) / Mathf.Max(0.01f, flyTime));
            rb.position = Vector2.Lerp(flyFrom, flyTo, k);
            rb.linearVelocity = Vector2.zero;
            if (k >= 1f || health.IsDead) EndFlight();
        }

        private void EndFlight()
        {
            if (!flying) return;
            flying = false;
            if (!health.IsDead) { rb.position = flyTo; transform.position = flyTo; }
            if (frozeMove) move.Frozen = false;
            frozeMove = false;
        }

        // ---------- every machine: what it looks and sounds like ----------

        [Rpc(SendTo.Everyone)]
        private void DropRpc(Vector2 at, float seconds)
        {
            var go = new GameObject("Lab Drop", typeof(LabDropMarker));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at;
            go.GetComponent<LabDropMarker>().Begin(circle, bigWalk != null && bigWalk.Length > 0 ? bigWalk[0] : null, landRadius, ridingScale, seconds);
            AudioManager.Play("fall", at, 0.5f, 1f / Mathf.Max(0.3f, seconds / 0.6f), 0.02f);
        }

        [Rpc(SendTo.Everyone)]
        private void LandedRpc(Vector2 at, float radius, bool big)
        {
            float d = radius * 2f;
            if (circle != null) FxPop.Spawn(at, new[] { circle }, new Color(1f, 0.95f, 0.8f, 0.8f), 8, d * 0.7f, d, 0.18f);
            if (ring != null) FxPop.Spawn(at, new[] { ring }, new Color(0.95f, 0.85f, 0.55f, 0.9f), 9, d, d * 1.6f, 0.35f);
            AudioManager.Play("thud", at, big ? 0.9f : 0.8f, big ? 1f : 0.85f, 0.05f);
            if (big) AudioManager.Play("woof", at, 0.6f, 0.9f, 0.05f);
            else
            {
                landedAt = Time.time;          // the squash as it lands
                Dust(at, 12, radius * 1.4f);   // dust thrown out all around
            }
            var me = NetPlayer.Local;
            if (me != null && CameraRig.Instance != null)
            {
                float dist = Vector2.Distance(me.transform.position, at);
                if (dist < radius * 4f) CameraRig.Instance.Shake((big ? 0.4f : 0.35f) * (1f - dist / (radius * 4f)));
            }
        }

        [Rpc(SendTo.Everyone)]
        private void RodeRpc(Vector2 at)
        {
            if (ring != null) FxPop.Spawn(at, new[] { ring }, new Color(1f, 1f, 1f, 0.8f), 9, 0.6f, 2f, 0.25f);
            AudioManager.Play("woof", at, 0.55f, 1.05f, 0.05f);
        }

        [Rpc(SendTo.Everyone)]
        private void CameOutRpc(Vector2 at)
        {
            if (ring != null) FxPop.Spawn(at, new[] { ring }, new Color(1f, 0.95f, 0.8f, 0.8f), 9, 1f, 2.4f, 0.3f);
            AudioManager.Play("poof", at, 0.6f, 1f, 0.05f);
        }

        [Rpc(SendTo.Everyone)]
        private void LickedRpc(Vector2 at, Vector2 dir)
        {
            // the bite: the dog crouches, lunges at the aim with its jaws wide, and snaps shut where it lands
            lickShownAt = Time.time;
            lungeDir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            if (aim != null && aim.Body != null) aim.Body.flipX = dir.x < 0f;
            Chomp(at + lungeDir * lickReach * 0.8f, lungeDir);
            AudioManager.Play("chomp", at, 0.8f, 0.7f, 0.08f);
            AudioManager.Play("woof", at, 0.5f, 0.85f, 0.05f);
        }

        // The bite marks and a puff of dust where the jaws close
        private void Chomp(Vector2 at, Vector2 dir)
        {
            if (circle == null) return;
            FxPop.Spawn(at, new[] { circle }, new Color(1f, 0.97f, 0.85f, 0.7f), 11, 0.4f, lickRadiusVisual, 0.14f);
            if (ring != null) FxPop.Spawn(at, new[] { ring }, new Color(1f, 0.9f, 0.7f, 0.9f), 11, 0.3f, lickRadiusVisual * 1.4f, 0.22f);
            for (int i = 0; i < 6; i++)
            {
                float a = (i + Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / 6f;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                FxPop.Spawn(at + d * 0.2f, new[] { circle }, new Color(0.88f, 0.8f, 0.66f, 0.7f), 10, 0.2f, 0.55f, 0.3f, 0f, d * 0.7f);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void LeapedRpc(Vector2 land, float time)
        {
            hopStart = Time.time;
            hopTime = time;
            hopTo = land;
            Dust(transform.position, 7, 1.1f);   // kicked up at take-off
            if (!IsOwner) aim.SetRemoteAim(land - (Vector2)transform.position);
            if (IsOwner)
            {
                flyFrom = rb.position;
                flyTo = land;
                flyStart = Time.time;
                flyTime = time;
                if (!flying) { frozeMove = !move.Frozen; move.Frozen = true; }
                flying = true;
            }
            AudioManager.Play("swing", transform.position, 0.6f, 0.65f, 0.05f);
            AudioManager.Play("woof", transform.position, 0.5f, 0.8f, 0.05f);
        }

        // Inside the big labrador: a quick crouch, the mouth open for as long as the tongue is out, then it settles
        private Sprite LickFrame(float since)
        {
            if (bigBite != null && bigBite.Length > 0 && Time.time >= windStart && Time.time < windStart + lickWindup && windStart > lickShownAt - 0.01f && since > 0f && windStart > lickShownAt) return bigBite[0];
            if (bigBite == null || bigBite.Length < 3 || since < 0f || since > BiteTime) return null;
            if (since < 0.06f) return bigBite[0];                 // crouch
            return since < 0.24f ? bigBite[1] : bigBite[2];       // jaws wide in the lunge, then snapped shut
        }
        private const float BiteTime = 0.8f;

        // Dust thrown out from `at`, in a ring
        private void Dust(Vector2 at, int count, float spread)
        {
            if (circle == null) return;
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / count;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                FxPop.Spawn(at + dir * spread * 0.25f, new[] { circle }, new Color(0.88f, 0.8f, 0.66f, 0.7f), 7, 0.3f, Random.Range(0.8f, 1.2f),
                            Random.Range(0.3f, 0.5f), 0f, dir * spread * Random.Range(0.6f, 1.1f));
            }
        }

        // While it is in the air a shadow grows where it will land: it shows everyone where to get out of the way
        private void UpdateShadow(bool air, float k)
        {
            if (!air || circle == null)
            {
                if (shadow != null && shadow.gameObject.activeSelf) shadow.gameObject.SetActive(false);
                return;
            }
            if (shadow == null)
            {
                var go = new GameObject("Leap Shadow", typeof(SpriteRenderer));
                go.transform.SetParent(SceneContainers.Fx, false);
                shadow = go.GetComponent<SpriteRenderer>();
                shadow.sprite = circle;
                shadow.sortingOrder = 1;
            }
            shadow.gameObject.SetActive(true);
            shadow.transform.position = hopTo;
            shadow.transform.localScale = Vector3.one * Mathf.Lerp(leapRadius * 0.4f, leapRadius * 2f, k);
            shadow.color = new Color(0f, 0f, 0f, Mathf.Lerp(0.1f, 0.35f, k));
        }

        /// <summary>Every machine: a puff where her mount was when it leaves (AdaMount calls this).</summary>
        public void MountPoof()
        {
            if (ring != null) FxPop.Spawn(transform.position, new[] { ring }, new Color(1f, 0.95f, 0.8f, 0.8f), 9, 0.4f, 1.4f, 0.25f);
        }

        private void LateUpdate()
        {
            var body = aim != null ? aim.Body : null;
            if (body == null) return;
            if (!basesSet)
            {
                bodyBase = body.transform.localPosition;
                if (mountRenderer != null) mountBase = mountRenderer.transform.localPosition;
                basesSet = true;
            }
            // Moving? Measured over a fixed 0.05 s, not frame to frame: a body that is smoothed (or a very fast frame)
            // moves only a hair per frame, and that must not read as standing still.
            if (Time.time >= nextMoveCheck)
            {
                if ((transform.position - lastPos).sqrMagnitude > 0.0009f) movingUntil = Time.time + 0.15f;
                lastPos = transform.position;
                nextMoveCheck = Time.time + 0.05f;
            }
            bool moving = Time.time < movingUntil;
            if (moving != wasMoving) animT = 0f;
            wasMoving = moving;
            animT += Time.deltaTime;
            Sprite labFrame = AdaDog.Frame(labIdle, labWalk, null, moving, animT, 0f);                      // the mount
            Sprite bigFrame = LickFrame(Time.time - lickShownAt) ?? AdaDog.Frame(bigIdle, bigWalk, null, moving, animT, 0f); // inside the big one

            bool inside = riding.Value && !health.IsDead;
            bool onMount = !inside && mount != null && mount.Mounted && !health.IsDead;
            // The hop of a leap: it rises for most of the flight, hangs, then slams down fast. It stretches going up and
            // coming down, and squashes when it lands (like McGregor's gorilla)
            float t = hopTime > 0f ? (Time.time - hopStart) / hopTime : 2f;
            bool air = inside && t >= 0f && t <= 1f;
            float hop = 0f;
            Vector2 stretch = Vector2.one;
            if (air)
            {
                float u = t < 0.7f ? 0.5f * t / 0.7f : 0.5f + 0.5f * (t - 0.7f) / 0.3f;
                hop = Mathf.Sin(u * Mathf.PI) * hopHeight;
                float pull = t < 0.15f ? t / 0.15f : t > 0.7f ? 1f : 1f - (t - 0.15f) / 0.55f * 0.6f;
                stretch = new Vector2(1f - 0.12f * pull, 1f + 0.2f * pull);
            }
            float sq = (Time.time - landedAt) / 0.25f;
            bool squashing = inside && !air && sq >= 0f && sq < 1f;
            if (squashing) stretch = new Vector2(1f + 0.3f * (1f - sq), 1f - 0.28f * (1f - sq));
            UpdateShadow(air, Mathf.Clamp01(t));

            if (inside && bigFrame != null) body.sprite = bigFrame;
            // the pose of a leap: legs stretched out in the air, crouched on landing
            if (air && bigWalk != null && bigWalk.Length > 0) body.sprite = bigWalk[0];
            else if (squashing && bigBite != null && bigBite.Length > 0) body.sprite = bigBite[0];
            // riding: she sits still and the dog runs; she bobs with its stride
            bool stride = moving && labWalk != null && labWalk.Length > 0 && ((int)(animT * 10f) % labWalk.Length) % 2 == 1;
            if (onMount && riderFrame != null) body.sprite = riderFrame;
            float size = inside ? ridingScale : 1f;
            body.transform.localScale = new Vector3(size * stretch.x, size * stretch.y, 1f);

            // (stretching about the middle would lift or sink its feet: keep them where they are)
            float feet = inside ? (stretch.y - 1f) * 0.94f * size : 0f;
            float since = Time.time - lickShownAt;
Vector3 lunge = Vector3.zero;
            body.transform.localPosition = lunge + bodyBase + Vector3.up * ((onMount ? 0.3f + (stride ? 1f / 16f : 0f) : 0f) + (inside ? 0.25f + hop + feet : 0f));
            aim.WeaponScale = inside || (poodles != null && poodles.Channeling) ? 0f : 1f; // no ball in hand while she whistles
            if (col != null) col.radius = inside ? baseRadius * 1.6f : baseRadius;

            if (mountRenderer != null)
            {
                mountRenderer.enabled = onMount;
                if (onMount)
                {
                    if (labFrame != null) mountRenderer.sprite = labFrame;
                    mountRenderer.flipX = body.flipX;
                    mountRenderer.transform.localPosition = mountBase;
                }
            }
        }

        // ---------- resets ----------

        public void ResetCooldown() { readyAt = serverReadyAt = 0f; lickReadyAt = leapReadyAt = serverLickAt = serverLeapAt = 0f; }

        public void ResetForMatch()
        {
            if (!IsServer) return;
            ComeOut(health.BaseMax);
            if (lab != null && lab.IsSpawned) lab.Remove();
            lab = null;
            labOut.Value = false;
            dropping.Value = false;
            serverReadyAt = 0f;
        }

        public override void OnNetworkDespawn()
        {
            if (shadow != null) Destroy(shadow.gameObject);
            if (IsServer && lab != null && lab.IsSpawned) lab.Remove();
            if (flying && move != null) move.Frozen = false;
            flying = false;
        }
    }
}
