using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// McGregor's Special (Space): his tattoos come alive. First he becomes the tiger (fast, swiping claws, right click
    /// pounces and claws all around where it lands). A kill as the tiger (a player or a dummy) unlocks the gorilla: press Special
    /// again before the tiger runs out to become it (big, slow, tough, heavy slams, right click leaps and launches everyone where
    /// it lands). If the tiger runs out first, the chance is gone. Each kill as the gorilla starts his time over. Each form lasts a few
    /// seconds; the cooldown starts when he is McGregor again.
    /// Runs early so the form's sprite is in place before the outline copies it.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class Tattoos : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset, ISkillAvailable, ISkillIcon
    {
        public const byte Man = 0, Tiger = 1, Gorilla = 2;

        [Header("Art")]
        [SerializeField] private Sprite[] manIdle;
        [SerializeField] private Sprite[] manRun;
        [SerializeField] private Sprite[] tigerIdle;
        [SerializeField] private Sprite[] tigerRun;
        [SerializeField] private Sprite[] gorillaIdle;
        [SerializeField] private Sprite[] gorillaRun;
        [SerializeField] private Sprite smokeSprite;
        [SerializeField] private Sprite circle;
        [SerializeField] private Sprite ring;
        [SerializeField] private Sprite crack;
        [Tooltip("The skill bar while he is the tiger: primary, secondary, special.")]
        [SerializeField] private Sprite[] tigerIcons;
        [Tooltip("The skill bar while he is the gorilla: primary, secondary, special.")]
        [SerializeField] private Sprite[] gorillaIcons;

        [Header("Special")]
        [SerializeField] private float cooldown = 30f;
        [SerializeField] private float tigerSeconds = 8f;
        [SerializeField] private float gorillaSeconds = 8f;
        [SerializeField] private float tigerSpeed = 1.35f;
        [SerializeField] private float gorillaSpeed = 0.85f;
        [Tooltip("Damage the gorilla takes, as a share (0.7 = 30% less).")]
        [SerializeField] private float gorillaDamageTaken = 0.7f;
        [SerializeField] private float gorillaScale = 1.3f;

        [Header("Tiger: right click pounce")]
        [SerializeField] private float pounceRange = 6f;
        [SerializeField] private float pounceTime = 0.35f;
        [SerializeField] private float pounceRadius = 1.8f;
        [SerializeField] private float pounceDamage = 22f;
        [SerializeField] private float pounceCooldown = 4f;

        [Header("Gorilla: right click leap")]
        [SerializeField] private float leapRange = 6f;
        [SerializeField] private float leapTime = 0.55f;
        [SerializeField] private float leapRadius = 2.2f;
        [SerializeField] private float leapDamage = 15f;
        [Tooltip("How long the people it lands on are up in the air (and stunned).")]
        [SerializeField] private float launchSeconds = 0.8f;
        [SerializeField] private float leapCooldown = 6f;

        private readonly NetworkVariable<byte> form = new NetworkVariable<byte>(Man);
        private readonly NetworkVariable<bool> banked = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<double> endsAt = new NetworkVariable<double>(0);

        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private PlayerController move;
        private Rigidbody2D rb;
        private bool flying, frozeMove;
        private Vector2 flyFrom, flyTo;
        private float flyStart, flyTime;
        private Punches punches;
        private float readyAt, serverReadyAt, leapReadyAt, serverLeapReadyAt;
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();

        // the leap, every machine: the body hops while the server slides him
        private float hopStart = -10f, hopTime;
        private bool serverLeaping;
        private float serverLandAt;
        private Vector2 serverLandAtPos;
        private byte serverLeapForm;
        private Vector3 bodyBase;
        private bool bodyBaseSet;
        private Vector2 hopTo;
        private byte hopForm;
        private float landedAt = -10f;
        private SpriteRenderer shadow;

        public byte Form => form.Value;
        /// <summary>How far the body is lifted by a leap right now (his hands go up with it).</summary>
        public Vector3 HopOffset { get; private set; }

        /// <summary>The skill bar icon for a slot in his current form (null = McGregor's own). The special shows the
        /// gorilla once it is banked.</summary>
        public Sprite IconFor(int slot)
        {
            var set = form.Value == Tiger ? tigerIcons : form.Value == Gorilla ? gorillaIcons : null;
            if (slot == 2 && banked.Value && form.Value == Tiger && gorillaIcons != null && gorillaIcons.Length > 2) return gorillaIcons[2];
            return set != null && slot < set.Length ? set[slot] : null;
        }
        public Sprite Icon => IconFor(2);
        public bool InForm => form.Value != Man;
        public bool Banked => banked.Value;
        public bool Leaping => Time.time < hopStart + hopTime;
        public float FormTimeLeft => IsSpawned && InForm ? Mathf.Max(0f, (float)(endsAt.Value - NetworkManager.ServerTime.Time)) : 0f;

        // the skill bar: dark while he is a form that cannot change, bright when he can become the gorilla
        public bool Available => form.Value == Man || (form.Value == Tiger && banked.Value);
        public float CooldownDuration => cooldown;
        public float CooldownRemaining => InForm ? 0f : Mathf.Max(0f, readyAt - Time.time);

        // the secondary slot while he is an animal
        public float LeapDuration => form.Value == Gorilla ? leapCooldown : pounceCooldown;
        public float LeapRemaining => Mathf.Max(0f, leapReadyAt - Time.time);

        public float TigerSeconds => tigerSeconds;
        public float GorillaSeconds => gorillaSeconds;
        public float TigerSpeed => tigerSpeed;
        public float GorillaSpeed => gorillaSpeed;
        public float GorillaDamageTaken => gorillaDamageTaken;
        public float PounceDamage => pounceDamage;
        public float PounceRadius => pounceRadius;
        public float PounceRange => pounceRange;
        public float LeapDamage => leapDamage;
        public float LeapRadius => leapRadius;
        public float LeapRange => leapRange;
        public float LaunchSeconds => launchSeconds;
        public float SpecialCooldown => cooldown;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            move = GetComponent<PlayerController>();
            rb = GetComponent<Rigidbody2D>();
            punches = GetComponent<Punches>();
        }

        public override void OnNetworkSpawn()
        {
            form.OnValueChanged += OnForm;
            if (IsServer) { health.Died += OnDied; Health.AnyDied += OnAnyDied; }
        }

        public override void OnNetworkDespawn()
        {
            EndFlight();
            form.OnValueChanged -= OnForm;
            if (IsServer) { health.Died -= OnDied; Health.AnyDied -= OnAnyDied; }
            if (IsOwner && move != null) move.SpeedMultiplier = 1f;
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner)
            {
                move.SpeedMultiplier = form.Value == Tiger ? tigerSpeed : form.Value == Gorilla ? gorillaSpeed : 1f;
                var k = Keyboard.current;
                if (k != null && k.spaceKey.wasPressedThisFrame && !InputGate.Blocked && CanAct)
                {
                    if (banked.Value && form.Value == Tiger) SpecialRpc();
                    else if (form.Value == Man && Time.time >= readyAt) SpecialRpc();
                }
                var m = Mouse.current;
                if (m != null && m.rightButton.wasPressedThisFrame && InForm && !InputGate.Blocked && CanAct
                    && !Leaping && Time.time >= leapReadyAt && Camera.main != null)
                {
                    leapReadyAt = Time.time + LeapDuration;
                    LeapRpc((Vector2)Camera.main.ScreenToWorldPoint(m.position.ReadValue()));
                }
            }
            if (IsServer) ServerUpdate();
        }

        // ---------- the forms ----------

        [Rpc(SendTo.Server)]
        private void SpecialRpc()
        {
            if (!CanAct) return;
            if (banked.Value && form.Value == Tiger) { banked.Value = false; SetForm(Gorilla); }
            else if (form.Value == Man && Time.time >= serverReadyAt - 0.2f) SetForm(Tiger);
        }

        private void SetForm(byte f)
        {
            if (form.Value == f) return;
            form.Value = f;
            endsAt.Value = NetworkManager.ServerTime.Time + (f == Tiger ? tigerSeconds : f == Gorilla ? gorillaSeconds : 0f);
            health.DamageTaken = f == Gorilla ? gorillaDamageTaken : 1f;
            if (f == Man) { serverReadyAt = Time.time + cooldown; banked.Value = false; } // an unused gorilla is lost with the tiger
            else { serverLeapReadyAt = 0f; if (punches != null) punches.ResetCooldown(); } // a new form starts with its primary and secondary ready
            if (punches != null) punches.ResetPassive();
            ChangedRpc(f);
        }

        private void ServerUpdate()
        {
            if (InForm && NetworkManager.ServerTime.Time >= endsAt.Value && !serverLeaping) SetForm(Man);
            if (serverLeaping && Time.time >= serverLandAt) Land();
        }

        // Anything he kills as the tiger (a player or a training dummy) banks the gorilla
        private void OnAnyDied(Health who)
        {
            if (who == health || who.LastAttacker != OwnerClientId || who.GetComponent<AdaDog>() != null) return;   // Ada's dogs are not kills
            if (form.Value == Gorilla)
            {
                // a kill as the gorilla starts his time over: he stays the gorilla while he keeps killing
                endsAt.Value = NetworkManager.ServerTime.Time + gorillaSeconds;
                BankedRpc();
                return;
            }
            if (form.Value != Tiger || banked.Value) return;
            banked.Value = true;
            BankedRpc();
        }

        private void OnDied()
        {
            banked.Value = false;
            serverLeaping = false;
            SetForm(Man);
        }

        private void OnForm(byte was, byte now)
        {
            if (IsOwner && now == Man && was != Man) readyAt = Time.time + cooldown;
            if (IsOwner) leapReadyAt = 0f;
            if (IsOwner && now != Man && punches != null) punches.ResetCooldown(); // the server does the same for its check
        }

        [Rpc(SendTo.Everyone)]
        private void ChangedRpc(byte f)
        {
            if (health.IsDead) return;
            Smoke(transform.position, f == Gorilla ? 10 : 7, f == Gorilla ? 1.3f : 1f);
            if (f == Tiger) AudioManager.Play("warning", transform.position, 0.6f, 1.6f);
            else if (f == Gorilla) AudioManager.Play("club_hit", transform.position, 1f, 0.6f);
            else AudioManager.Play("swing", transform.position, 0.6f, 0.8f);
            if (IsOwner && CameraRig.Instance != null && f != Man) CameraRig.Instance.Shake(0.15f);
        }

        [Rpc(SendTo.Everyone)]
        private void BankedRpc()
        {
            AudioManager.Play("driver", transform.position, 0.9f, 0.7f);
            if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(0.1f);
        }

        // ---------- the leaps ----------

        [Rpc(SendTo.Server)]
        private void LeapRpc(Vector2 cursor)
        {
            if (!InForm || serverLeaping || !CanAct || Time.time < serverLeapReadyAt - 0.2f) return;
            bool gorilla = form.Value == Gorilla;
            serverLeapReadyAt = Time.time + (gorilla ? leapCooldown : pounceCooldown);
            float range = gorilla ? leapRange : pounceRange, time = gorilla ? leapTime : pounceTime;

            Vector2 from = transform.position;
            Vector2 to = cursor - from;
            if (to.sqrMagnitude > range * range) to = to.normalized * range;
            Vector2 land = from + to;
            if (Arena.Instance != null) land = Arena.Instance.Clamp(land, 0.5f);
            land = FreeSpot(land); // over walls, but never landing in one

            serverLeaping = true;
            serverLeapForm = form.Value;
            serverLandAt = Time.time + time;
            serverLandAtPos = land;
            LeapedRpc(land, time);
        }

        // The landing spot: where he aimed, or the nearest spot near it where he fits (never inside a wall)
        private Vector2 FreeSpot(Vector2 p)
        {
            const float clearance = 0.4f;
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
            overlaps.Clear();
            Physics2D.OverlapCircle(p, r, ContactFilter2D.noFilter, overlaps);
            foreach (var c in overlaps)
                if (c != null && !c.isTrigger && c.attachedRigidbody == null) return false;
            return true;
        }

        // ---------- owner: the flight. Movement is his own machine's, so it carries him over whatever is below ----------

        private void FixedUpdate()
        {
            if (!IsOwner || !flying || rb == null) return;
            float k = Mathf.Clamp01((Time.time - flyStart) / Mathf.Max(0.01f, flyTime));
            rb.position = Vector2.Lerp(flyFrom, flyTo, k);
            rb.linearVelocity = Vector2.zero;
            if (k >= 1f || health.IsDead) EndFlight();
        }

        private void EndFlight()
        {
            if (!flying) return;
            flying = false;
            if (!health.IsDead && rb != null) { rb.position = flyTo; transform.position = flyTo; }
            if (frozeMove && move != null) move.Frozen = false;
            frozeMove = false;
        }

        [Rpc(SendTo.Everyone)]
        private void LeapedRpc(Vector2 land, float time)
        {
            hopStart = Time.time;
            hopTime = time;
            hopTo = land;
            if (IsOwner && rb != null)
            {
                flyFrom = rb.position;
                flyTo = land;
                flyStart = Time.time;
                flyTime = time;
                if (!flying && move != null) { frozeMove = !move.Frozen; move.Frozen = true; }
                flying = true;
            }
            hopForm = form.Value;
            if (!IsOwner) aim.SetRemoteAim(land - (Vector2)transform.position);
            AudioManager.Play("swing", transform.position, 0.8f, form.Value == Gorilla ? 0.6f : 1.2f);
            if (form.Value == Gorilla)
            {
                AudioManager.Play("driver", transform.position, 0.5f, 0.7f);
                Smoke(transform.position, 6, 0.9f); // dust kicked up at take-off
                if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(0.08f);
            }
        }

        private void Land()
        {
            serverLeaping = false;
            bool gorilla = serverLeapForm == Gorilla;
            Vector2 center = serverLandAtPos;
            float radius = gorilla ? leapRadius : pounceRadius;
            float damage = gorilla ? leapDamage : pounceDamage;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(center, radius + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || target.Untargetable || !hitOnce.Add(target)) continue;
                Vector2 away = (Vector2)target.transform.position - center;
                if (away.sqrMagnitude > radius * radius) continue;
                away = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up;
                target.TakeDamage(damage, away, OwnerClientId);
                if (gorilla) target.GetComponent<StatusEffects>()?.Launch(launchSeconds);
                else target.GetComponent<Displacement>()?.Slide((Vector2)target.transform.position + away * 0.8f, 0.12f);
            }
            LandedRpc(center, gorilla);
        }

        [Rpc(SendTo.Everyone)]
        private void LandedRpc(Vector2 at, bool gorilla)
        {
            float radius = gorilla ? leapRadius : pounceRadius;
            if (gorilla)
            {
                landedAt = Time.time;
                AudioManager.Play("club_hit", at, 1f, 0.45f, 0.05f);
                AudioManager.Play("stun", at, 1f, 0.6f, 0.05f);
                AudioManager.Play("driver", at, 0.6f, 0.55f, 0.05f);

                // Everyone close by feels it, not just him
                var me = NetPlayer.Local;
                if (me != null && CameraRig.Instance != null)
                {
                    float d = Vector2.Distance(me.transform.position, at);
                    if (IsOwner) CameraRig.Instance.Shake(0.55f);
                    else if (d < radius * 4f) CameraRig.Instance.Shake(0.45f * (1f - d / (radius * 4f)));
                }

                // A white flash, then two shockwaves: a fast bright one and a slower wide one
                Fx(circle, at, new Color(1f, 0.97f, 0.85f, 0.75f), radius * 0.8f, radius * 1.6f, 0.12f, 9);
                Fx(ring, at, new Color(1f, 0.9f, 0.6f, 0.9f), radius * 0.6f, radius * 2.1f, 0.3f, 9);
                Fx(ring, at, new Color(0.95f, 0.8f, 0.55f, 0.5f), radius * 1.2f, radius * 3.2f, 0.6f, 8);

                // The floor cracks under him and slowly fades
                if (crack != null)
                {
                    float size = radius * 2f / Mathf.Max(0.01f, crack.bounds.size.x) * 0.9f;
                    var c = Fx(crack, at, Color.white, size, size, 2.5f, -8);
                    c.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                }

                // Dust thrown out all around
                for (int i = 0; i < 14; i++)
                {
                    float a = (i + Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / 14;
                    Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var puff = Fx(smokeSprite, at + dir * radius * 0.3f, Color.white, Random.Range(1.2f, 1.9f), Random.Range(2.2f, 3f), Random.Range(0.45f, 0.7f), 7);
                    puff.AddComponent<SmokeDrift>().Begin(dir * radius * Random.Range(2.2f, 3.4f));
                }
            }
            else
            {
                // claw marks in every direction
                Fx(ring, at, new Color(1f, 0.6f, 0.2f, 0.9f), 0.3f, radius * 2f, 0.25f, 4);
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f + Random.Range(-0.2f, 0.2f);
                    Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var go = new GameObject("Claw Mark", typeof(SpriteRenderer));
                    go.transform.SetParent(SceneContainers.Fx, true);
                    go.transform.position = at + d * radius * 0.55f;
                    go.transform.localScale = new Vector3(radius * 0.9f, 0.08f, 1f);
                    go.transform.rotation = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg + 20f);
                    var sr = go.GetComponent<SpriteRenderer>();
                    sr.sprite = circle;
                    sr.color = new Color(1f, 0.92f, 0.8f, 0.95f);
                    sr.sortingOrder = 5;
                    go.AddComponent<FadeOut>().seconds = 0.3f;
                }
                AudioManager.Play("swing", at, 1f, 1.7f);
                AudioManager.Play("club_hit", at, 0.8f, 1.3f);
                if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(0.15f);
            }
        }

        // ---------- visuals ----------

        private void LateUpdate()
        {
            if (!IsSpawned || aim.Body == null) return;
            var body = aim.Body;
            if (!bodyBaseSet) { bodyBase = body.transform.localPosition; bodyBaseSet = true; }

            // The form's frame in place of McGregor's (same frame number, idle or running)
            byte f = health.IsDead ? Man : form.Value;
            if (f == Gorilla && HasOwnGorillaFrames()) body.sprite = GorillaFrame(body.sprite);   // the gorilla has more frames than McGregor
            else if (f != Man) body.sprite = Swap(body.sprite, f == Tiger ? tigerIdle : gorillaIdle, f == Tiger ? tigerRun : gorillaRun);
            body.transform.localScale = Vector3.one * (f == Gorilla ? gorillaScale : 1f);

            // The hop of a leap. The gorilla rises for most of it, hangs, then slams down fast
            float t = hopTime > 0f ? (Time.time - hopStart) / hopTime : 2f;
            bool air = t >= 0f && t <= 1f;
            float h = 0f;
            Vector2 stretch = Vector2.one;
            if (air && hopForm == Gorilla)
            {
                float u = t < 0.7f ? 0.5f * t / 0.7f : 0.5f + 0.5f * (t - 0.7f) / 0.3f;
                h = Mathf.Sin(u * Mathf.PI) * 2f;
                float pull = t < 0.15f ? t / 0.15f : t > 0.7f ? 1f : 1f - (t - 0.15f) / 0.55f * 0.6f;
                stretch = new Vector2(1f - 0.15f * pull, 1f + 0.25f * pull); // stretched going up and coming down
            }
            else if (air) h = Mathf.Sin(t * Mathf.PI) * 0.6f;
            // The squash when the gorilla hits the ground
            float sq = (Time.time - landedAt) / 0.25f;
            if (!air && sq >= 0f && sq < 1f) stretch = new Vector2(1f + 0.4f * (1f - sq), 1f - 0.35f * (1f - sq));

            float scale = f == Gorilla ? gorillaScale : 1f;
            body.transform.localScale = new Vector3(scale * stretch.x, scale * stretch.y, 1f);
            body.transform.localPosition = bodyBase + Vector3.up * h;
            HopOffset = Vector3.up * h;
            UpdateShadow(air && hopForm == Gorilla, Mathf.Clamp01(t));
        }

        // While the gorilla is in the air a shadow grows where he will land: it shows everyone where to get out of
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

        public override void OnDestroy()
        {
            if (shadow != null) Destroy(shadow.gameObject);
            base.OnDestroy();
        }

        // The gorilla has its own number of frames (a breathing idle, a longer knuckle-walk), so it picks them by time; McGregor's
        // animator still says whether he is idle or running.
        private bool HasOwnGorillaFrames() =>
            gorillaIdle != null && gorillaRun != null && gorillaIdle.Length > 0 && gorillaRun.Length > 0
            && (gorillaIdle.Length != manIdle.Length || gorillaRun.Length != manRun.Length);

        private Sprite GorillaFrame(Sprite current)
        {
            bool running = System.Array.IndexOf(manRun, current) >= 0;
            if (!running && System.Array.IndexOf(manIdle, current) < 0) return current;
            var frames = running ? gorillaRun : gorillaIdle;
            return frames[(int)(Time.time * (running ? 11f : 3f)) % frames.Length];
        }

        private Sprite Swap(Sprite s, Sprite[] idle, Sprite[] run)
        {
            int i = System.Array.IndexOf(manIdle, s);
            if (i >= 0 && idle != null && i < idle.Length) return idle[i];
            i = System.Array.IndexOf(manRun, s);
            if (i >= 0 && run != null && i < run.Length) return run[i];
            return s;
        }

        private void Smoke(Vector2 at, int count, float size)
        {
            if (smokeSprite == null) return;
            for (int i = 0; i < count; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f);
                Vector2 d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                var go = Fx(smokeSprite, at + d * Random.Range(0.1f, 0.4f), Color.white, 0.6f * size, 1.1f * size, Random.Range(0.45f, 0.7f), 6);
                go.AddComponent<SmokeDrift>().Begin(d * Random.Range(1.5f, 3f) * size);
            }
        }

        private static GameObject Fx(Sprite sprite, Vector2 at, Color color, float from, float to, float seconds, int order)
        {
            var go = new GameObject("Tattoo FX", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, true);
            go.transform.position = at;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            go.AddComponent<FadeAway>().Begin(from, to, seconds);
            return go;
        }

        public void ResetForMatch()
        {
            if (IsServer) { banked.Value = false; serverLeaping = false; SetForm(Man); serverReadyAt = 0f; serverLeapReadyAt = 0f; }
            ResetCooldownRpc();
        }

        [Rpc(SendTo.Owner)]
        private void ResetCooldownRpc() { readyAt = 0f; leapReadyAt = 0f; }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; leapReadyAt = 0f; serverLeapReadyAt = 0f; }
    }

    /// <summary>Fades a sprite out without touching its scale (a claw mark keeps its long thin shape).</summary>
    public class FadeOut : MonoBehaviour
    {
        public float seconds = 0.3f;
        private float t;
        private SpriteRenderer sr;
        private Color start;

        private void Start() { sr = GetComponent<SpriteRenderer>(); start = sr.color; }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.0001f, seconds));
            sr.color = new Color(start.r, start.g, start.b, start.a * (1f - k));
            if (k >= 1f) Destroy(gameObject);
        }
    }
}
