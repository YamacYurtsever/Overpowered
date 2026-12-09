using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// One of Ada's dogs: a brown toy poodle (her Secondary) or the big labrador (her Special, while she is not inside
    /// it). A body the server runs, like a training dummy, so every ability can hit it. It waits where it is; an enemy
    /// in range is chased and bitten for as long as they stay close (if they get away the dog stays where it lost them);
    /// otherwise it runs after her latest tennis ball and settles where it exploded. Damage it does counts as hers.
    /// It never bumps into her, and her own attacks pass it by.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(Health))]
    public class AdaDog : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Sprite[] idleFrames = new Sprite[0];
        [SerializeField] private Sprite[] walkFrames = new Sprite[0];
        [SerializeField] private Sprite[] biteFrames = new Sprite[0];
        [Tooltip("The poodle's name tag: its own tiny sprite (one per look), sitting on the collar of whichever frame is showing.")]
        [SerializeField] private SpriteRenderer tag;
        [SerializeField] private Sprite[] tagSprites = new Sprite[0];
        [Tooltip("Looks it comes in (the poodles: M, A, R and S on their collars). Each frame list holds every look's frames, one look after another.")]
        [SerializeField] private int variants = 1;
        [SerializeField] private float speed = 4.5f;
        [Tooltip("An enemy this close is chased.")]
        [SerializeField] private float sightRange = 4f;
        [Tooltip("The chase ends when the enemy is farther than this.")]
        [SerializeField] private float loseRange = 6f;
        [SerializeField] private float biteRange = 0.9f;
        [SerializeField] private float biteDamage = 5f;
        [SerializeField] private float biteCooldown = 0.7f;
        [Tooltip("With no enemy near, it runs after her latest tennis ball and settles where it went off.")]
        [SerializeField] private bool followsBalls = true;
        [Tooltip("The big labrador (her Special), not a poodle.")]
        [SerializeField] private bool big;
        [SerializeField] private float acceleration = 40f;
        [SerializeField] private float hitStagger = 0.2f;

        public static readonly List<AdaDog> All = new List<AdaDog>();

        // Play mode starts without a domain reload here: clear what the last session left behind
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearStatics() => All.Clear();

        private readonly NetworkVariable<ulong> owner = new NetworkVariable<ulong>(Health.NoAttacker);
        private readonly NetworkVariable<bool> faceLeft = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<int> variant = new NetworkVariable<int>(0);

        public Health Health { get; private set; }
        public ulong Owner => owner.Value;
        public bool FollowsBalls => followsBalls;
        public float BiteDamage => biteDamage;
        /// <summary>Which look it has (a poodle's letter: 0 M, 1 A, 2 R, 3 S).</summary>
        public int Variant => variant.Value;
        /// <summary>The big labrador, not a poodle.</summary>
        public bool Big => big;

        private Rigidbody2D rb;
        private StatusEffects status;
        private Displacement slide;
        private Collider2D col;
        private SpriteOutline outline;
        private ulong initOwner = Health.NoAttacker;
        private int initVariant;
        // the tag swings a little on the collar, like a pendulum hung from its top edge
        private float swingAngle, swingSpeed, lastTagVx;
        private Vector3 lastTagWorld;
        private bool swingStarted;
        private const float SwingStiffness = 500f, SwingDamping = 9f, SwingKick = 40f, SwingMax = 45f;

        private void SwingTag(Vector3 rest)
        {
            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
            Vector3 world = transform.TransformPoint(rest);
            if (swingStarted)
            {
                float vx = (world.x - lastTagWorld.x) / dt;
                float ax = Mathf.Clamp((vx - lastTagVx) / dt, -250f, 250f);
                // gravity pulls it back to hanging; the dog speeding up or stopping flings it the other way
                swingSpeed += (-SwingStiffness * swingAngle - SwingDamping * swingSpeed - SwingKick * ax) * dt;
                swingAngle = Mathf.Clamp(swingAngle + swingSpeed * dt, -SwingMax, SwingMax);
                lastTagVx = vx;
            }
            swingStarted = true;
            lastTagWorld = world;
            float sway = Mathf.Sin(Time.time * 2.6f + (int)(owner.Value % 7)) * 2.5f;   // a faint sway even when it stands still
            float angle = swingAngle + sway;
            // hinged at the top edge of the tag, not its middle
            float hang = tag.sprite != null ? tag.sprite.rect.height * 0.5f / tag.sprite.pixelsPerUnit * tag.transform.localScale.y : 0f;
            var rot = Quaternion.Euler(0f, 0f, angle);
            tag.transform.localRotation = rot;
            tag.transform.localPosition = rest + new Vector3(0f, hang, 0f) + rot * new Vector3(0f, -hang, 0f);
        }

        private int shownVariant = -1;
        private Vector2 tagOffset;
        private Sprite[] idleV, walkV, biteV;
        private Vector2 home;
        private Health target;
        private int ballSeen = -1;
        private float nextBiteAt, staggerUntil, endsAt = -1f;
        private bool ignoring;
        private Vector3 lastPos;
        private float animT, biteShownAt = -10f;
        private bool wasMoving;
        private float movingUntil, nextMoveCheck;
        private readonly List<Collider2D> overlaps = new List<Collider2D>();

        /// <summary>Server, before spawning: whose dog this is.</summary>
        public void Init(ulong ownerId, int look = 0) { initOwner = ownerId; initVariant = look; }

        /// <summary>Server: it goes away after this many seconds (the big labrador).</summary>
        public void Expire(float seconds) => endsAt = Time.time + seconds;

        /// <summary>Server: seconds until it goes away by itself (0 if it does not).</summary>
        public float TimeLeft => endsAt < 0f ? 0f : Mathf.Max(0f, endsAt - Time.time);

        /// <summary>Is `h` one of `ownerId`'s own: her player or one of her dogs (her attacks pass these by).</summary>
        public static bool IsOwn(Health h, ulong ownerId)
        {
            if (h == null || ownerId == Health.NoAttacker) return false;
            var p = h.GetComponent<NetPlayer>();
            if (p != null) return p.OwnerClientId == ownerId;
            var d = h.GetComponent<AdaDog>();
            return d != null && d.Owner == ownerId;
        }

        private void Awake()
        {
            Health = GetComponent<Health>();
            rb = GetComponent<Rigidbody2D>();
            status = GetComponent<StatusEffects>();
            slide = GetComponent<Displacement>();
            col = GetComponent<Collider2D>();
            // Where the tag sits in the prefab (facing right, in the frame the prefab shows) is what you tune by hand;
            // the game only adds how far the collar moves in other frames.
            if (tag != null && body != null && body.sprite != null && AdaDogAnchors.TryGetTag(body.sprite.name, out var home))
                tagOffset = (Vector2)tag.transform.localPosition - home;
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            home = transform.position;
            lastPos = transform.position;
            if (IsServer)
            {
                if (initOwner != Health.NoAttacker) owner.Value = initOwner;
                variant.Value = Mathf.Clamp(initVariant, 0, Mathf.Max(0, variants - 1));
                Health.Damaged += OnDamaged;
                Health.Died += OnDied;
                var balls = OwnerBalls();
                if (balls != null && balls.Latest(out int id, out _, out _)) ballSeen = id; // only balls thrown after it came
            }
            else rb.bodyType = RigidbodyType2D.Kinematic; // the server moves it; everyone else sees it
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (IsServer) { Health.Damaged -= OnDamaged; Health.Died -= OnDied; }
        }

        private void OnDamaged(float dmg, Vector2 d) => staggerUntil = Time.time + hitStagger;

        // Dogs do not come back: it goes away once its death has played
        private void OnDied() { if (IsServer) Invoke(nameof(Remove), 0.6f); }

        /// <summary>Server: take it off the map now.</summary>
        public void Remove()
        {
            if (IsServer && IsSpawned) NetworkObject.Despawn(true);
        }

        private AdaBalls OwnerBalls()
        {
            var h = NetPlayer.HealthOf(owner.Value);
            return h != null ? h.GetComponent<AdaBalls>() : null;
        }

        // ---------- server: the brain ----------

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned) return;
            if (endsAt > 0f && Time.time >= endsAt && !Health.IsDead) { Remove(); return; }
            if (Health.IsDead || (status != null && status.IsStunned) || (slide != null && slide.Sliding) || MatchManager.Locked) return;
            if (Time.time < staggerUntil) return; // knockback shows

            Vector2 at = rb.position;
            if (target != null && !StillChasing(at)) { target = null; home = at; } // lost them: this is its place now
            if (target == null) target = Nearest(at);

            Vector2 want = Vector2.zero;
            if (target != null)
            {
                Vector2 to = (Vector2)target.transform.position - at;
                if (to.magnitude <= biteRange)
                {
                    if (Time.time >= nextBiteAt) Bite(to);
                }
                else want = to.normalized * speed;
                Face(to.x);
            }
            else
            {
                Vector2 goal = home;
                // while she is inside her big labrador the poodles stay with it (unless locked onto an enemy, above)
                var her = !big ? NetPlayer.HealthOf(owner.Value) : null;
                var herLab = her != null && !her.IsDead ? her.GetComponent<AdaLab>() : null;
                if (herLab != null && herLab.Riding)
                {
                    Vector2 lab = her.transform.position;
                    Vector2 away = at - lab;
                    float keep = 1.5f + 0.4f * variant.Value;           // each poodle keeps its own distance, so they do not stack
                    if (away.magnitude > keep)
                    {
                        float rush = away.magnitude > 5f ? 1.6f : 1f;   // and they hurry to catch up when left behind
                        want = -away.normalized * speed * rush;
                        Face(-away.x);
                    }
                    home = at;                                           // where it stops is its place when she steps out
                    if (status != null) want *= status.SpeedFactor;
                    rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, want, acceleration * Time.fixedDeltaTime);
                    return;
                }
                var balls = followsBalls ? OwnerBalls() : null;
                if (balls != null && balls.Latest(out int id, out Vector2 ballAt, out bool exploded) && id != ballSeen)
                {
                    goal = ballAt;
                    if (exploded) { home = ballAt; ballSeen = id; } // it settles where the ball went off
                }
                Vector2 to = goal - at;
                if (to.sqrMagnitude > 0.09f) { want = to.normalized * speed; Face(to.x); }
            }
            if (status != null) want *= status.SpeedFactor;
            rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, want, acceleration * Time.fixedDeltaTime);
        }

        private void Face(float dx) { if (Mathf.Abs(dx) > 0.05f && faceLeft.Value != dx < 0f) faceLeft.Value = dx < 0f; }

        private bool Enemy(Health h)
        {
            if (h == null || h == Health || h.IsDead || h.Untargetable || IsOwn(h, owner.Value)) return false;
            var hide = h.GetComponent<Concealment>();
            return hide == null || !hide.Hidden;
        }

        private bool StillChasing(Vector2 at) =>
            Enemy(target) && ((Vector2)target.transform.position - at).sqrMagnitude <= loseRange * loseRange;

        private Health Nearest(Vector2 at)
        {
            Health best = null;
            float bestSq = sightRange * sightRange;
            overlaps.Clear();
            Physics2D.OverlapCircle(at, sightRange, ContactFilter2D.noFilter, overlaps);
            foreach (var c in overlaps)
            {
                var h = c.GetComponentInParent<Health>();
                if (!Enemy(h)) continue;
                float sq = ((Vector2)h.transform.position - at).sqrMagnitude;
                if (sq >= bestSq || !DummyAI.ClearLine(at, h.transform.position)) continue;
                best = h;
                bestSq = sq;
            }
            return best;
        }

        private void Bite(Vector2 to)
        {
            nextBiteAt = Time.time + biteCooldown;
            target.TakeDamage(biteDamage, to.sqrMagnitude > 0.0001f ? to.normalized : Vector2.right, owner.Value);
            BitRpc(target.transform.position);
        }

        [Rpc(SendTo.Everyone)]
        private void BitRpc(Vector2 at)
        {
            biteShownAt = Time.time;
            if (Mathf.Abs(at.x - transform.position.x) > 0.05f) body.flipX = at.x < transform.position.x;
            bool big = Big;
            AudioManager.Play("chomp", at, big ? 0.55f : 0.35f, big ? 0.75f : 1.15f, 0.12f);
        }

        // This dog's look's frames out of a list that holds every look's, one after another
        private Sprite[] Look(Sprite[] all)
        {
            if (all == null || variants <= 1) return all;
            int n = all.Length / variants;
            var part = new Sprite[n];
            System.Array.Copy(all, Mathf.Clamp(shownVariant, 0, variants - 1) * n, part, 0, n);
            return part;
        }

        /// <summary>Every machine: the frame to show, `animT` seconds into its idle, walk or bite.</summary>
        public static Sprite Frame(Sprite[] idle, Sprite[] walk, Sprite[] bite, bool moving, float animT, float sinceBite)
        {
            if (bite != null && bite.Length > 0 && sinceBite >= 0f && sinceBite < bite.Length / 12f)
                return bite[Mathf.Min(bite.Length - 1, (int)(sinceBite * 12f))];
            if (moving && walk != null && walk.Length > 0) return walk[(int)(animT * 10f) % walk.Length];
            if (idle != null && idle.Length > 0) return idle[(int)(animT * 5f) % idle.Length];
            return null;
        }

        // ---------- every machine: looks ----------

        private void Update()
        {
            if (!ignoring && col != null && owner.Value != Health.NoAttacker)
            {
                var her = NetPlayer.HealthOf(owner.Value);
                var herCol = her != null ? her.GetComponent<Collider2D>() : null;
                if (herCol != null) { Physics2D.IgnoreCollision(col, herCol, true); ignoring = true; }
            }
            if (owner.Value != Health.NoAttacker && body != null)
            {
                if (outline == null) outline = SpriteOutline.Add(body, NetPlayer.ColorOf(owner.Value), true, 0.035f);
                outline.SetColor(NetPlayer.ColorOf(owner.Value));
            }
        }

        private void LateUpdate()
        {
            if (body == null) return;
            if (Time.time - biteShownAt > 0.3f) body.flipX = faceLeft.Value;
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
            if (shownVariant != variant.Value)
            {
                shownVariant = variant.Value;
                idleV = Look(idleFrames); walkV = Look(walkFrames); biteV = Look(biteFrames);
            }
            var frame = Frame(idleV, walkV, biteV, moving, animT, Time.time - biteShownAt);
            if (frame != null) body.sprite = frame;
            if (tag != null)
            {
                int look = Mathf.Clamp(shownVariant, 0, Mathf.Max(0, tagSprites.Length - 1));
                bool has = frame != null && tagSprites.Length > 0 && AdaDogAnchors.TryGetTag(frame.name, out _);
                tag.enabled = has;
                if (has)
                {
                    AdaDogAnchors.TryGetTag(frame.name, out var at);
                    tag.sprite = tagSprites[look];
                    // it sits on the collar, on whichever side the dog faces (the letter itself never mirrors)
                    Vector2 pos = at + tagOffset;
                    var rest = new Vector3(body.flipX ? -pos.x : pos.x, pos.y, 0f);
                    SwingTag(rest);
                }
            }
        }
    }
}
