using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// McGregor's Primary (left click, hold): punches. Jab, jab, cross: every third punch in a row is a cross that hits
    /// harder and knocks back. Melee: the server checks who is in front of him the moment he punches.
    /// After 5 punches that hit he puts on gloves, and his punches hit harder. A while without landing a punch and they
    /// come off again (the count toward them resets the same way).
    /// </summary>
    public class Punches : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset, ISkillIcon
    {
        [SerializeField] private Sprite fistSprite;
        [SerializeField] private Sprite gloveSprite;
        [SerializeField] private float cooldown = 0.28f;
        [SerializeField] private float arc = 80f;
        [Tooltip("Short on purpose: the punch has no wall check, so it must not reach the far side of a wall.")]
        [SerializeField] private float reach = 1.3f;
        [SerializeField] private float jabDamage = 8f;
        [SerializeField] private float crossDamage = 14f;
        [SerializeField] private float crossKnockback = 1.5f;
        [Tooltip("A pause longer than this starts the combo again from the first jab.")]
        [SerializeField] private float comboWindow = 0.9f;
        [Header("Gloves")]
        [SerializeField] private int hitsForGloves = 5;
        [SerializeField] private float gloveDamage = 1.5f;
        [Tooltip("Seconds without a punch that hits before the gloves come off (and the count toward them starts over).")]
        [SerializeField] private float gloveTimeout = 4f;
        [Header("Tiger (Special): claw swipes. 5 hits give silver claws")]
        [SerializeField] private Sprite pawSprite;
        [SerializeField] private Sprite silverPawSprite;
        [SerializeField] private Sprite clawSlashSprite;
        [SerializeField] private float tigerCooldown = 0.22f;
        [SerializeField] private float tigerArc = 120f;
        [SerializeField] private float tigerReach = 1.4f;
        [SerializeField] private float tigerSwipe = 11f;
        [SerializeField] private float tigerBigSwipe = 15f;
        [Header("Gorilla (Special): heavy slams. 5 hits give gold fists")]
        [SerializeField] private Sprite gorillaFistSprite;
        [SerializeField] private Sprite goldFistSprite;
        [Tooltip("Every so often the gold fists flash this frame (a glint), so they read as shiny.")]
        [SerializeField] private Sprite goldShineSprite;
        [SerializeField] private float gorillaCooldown = 0.5f;
        [SerializeField] private float gorillaArc = 120f;
        [SerializeField] private float gorillaReach = 1.7f;
        [Tooltip("How much further out the gorilla's fists sit than McGregor's, so they hang outside his big body and clear of his face.")]
        [SerializeField] private float gorillaHandOut = 0f;
        [SerializeField] private float gorillaJab = 25f;
        [Tooltip("Every third hit: both fists slam the ground in front of him, hitting everyone around that spot.")]
        [SerializeField] private float gorillaCross = 40f;
        [SerializeField] private float gorillaKnockback = 1.5f;
        [Tooltip("How far the slam pushes people away from where it lands.")]
        [SerializeField] private float gorillaCrossKnockback = 1.5f;
        [SerializeField] private float gorillaSlamRadius = 1.6f;
        [Tooltip("The slam throws them up for this long (stunned).")]
        [SerializeField] private float gorillaSlamLaunch = 0.5f;
        [Header("Gorilla hit effects")]
        [SerializeField] private Sprite ring;
        [SerializeField] private Sprite smokeSprite;
        [SerializeField] private Sprite crack;

        private const float PunchTime = 0.12f;

        private readonly NetworkVariable<bool> gloved = new NetworkVariable<bool>(false);
        private readonly NetworkVariable<int> hits = new NetworkVariable<int>(0);
        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private float nextPunch, serverNextPunch, lastPunch, serverLastHit, localLastHit;
        private int combo;
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();

        // animation, every machine
        private float animStart = -10f;
        private Vector2 animDir = Vector2.right;
        private bool animCross;
        private int animSide = 1;
        private byte animForm;
        private int showing = -1;
        private Tattoos tattoos;

        // His second fist: the held "weapon" is his right hand, this is his left, made when he spawns
        private SpriteRenderer offHand;
        private SpriteOutline offOutline;
        private NetPlayer net;
        private const float HandSpacing = 0.3f;
        private const float AimPoint = 0.55f; // how far in front of the guard both fists aim (they meet there)
        private Color outlineColor;

        public bool Gloved => gloved.Value;
        public int Hits => hits.Value;
        public int HitsForGloves => hitsForGloves;
        public float GloveDamage => gloveDamage;
        public float GloveTimeout => gloveTimeout;
        /// <summary>Seconds until the gloves come off (or the count resets) without another hit.</summary>
        public float GloveTimeLeft => Mathf.Max(0f, localLastHit + gloveTimeout - Time.time);
        private byte Form => tattoos != null ? tattoos.Form : Tattoos.Man;
        private float Cd => Form == Tattoos.Tiger ? tigerCooldown : Form == Tattoos.Gorilla ? gorillaCooldown : cooldown;
        private float ArcNow => Form == Tattoos.Tiger ? tigerArc : Form == Tattoos.Gorilla ? gorillaArc : arc;
        private float ReachNow => Form == Tattoos.Tiger ? tigerReach : Form == Tattoos.Gorilla ? gorillaReach : reach;
        private float DamageFor(bool cross) => Form == Tattoos.Tiger ? (cross ? tigerBigSwipe : tigerSwipe)
            : Form == Tattoos.Gorilla ? (cross ? gorillaCross : gorillaJab) : (cross ? crossDamage : jabDamage);
        private float KnockFor(bool cross) => Form == Tattoos.Gorilla ? (cross ? gorillaCrossKnockback : gorillaKnockback)
            : Form == Tattoos.Man && cross ? crossKnockback : 0f;
        /// <summary>What the 5-hit passive is called in his current form.</summary>
        public string PassiveName => Form == Tattoos.Tiger ? "SILVER CLAWS" : Form == Tattoos.Gorilla ? "GOLD FISTS" : "GLOVES";
        public float TigerSwipe => tigerSwipe;
        public float TigerBigSwipe => tigerBigSwipe;
        public float GorillaJab => gorillaJab;
        public float GorillaCross => gorillaCross;
        public float JabDamage => jabDamage;
        public float CrossDamage => crossDamage;
        public float Reach => reach;
        public float CooldownDuration => Cd;
        public Sprite Icon => tattoos != null ? tattoos.IconFor(0) : null;
        public float CooldownRemaining => Mathf.Max(0f, nextPunch - Time.time);

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            tattoos = GetComponent<Tattoos>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) health.Died += TakeOffGloves;
            net = GetComponent<NetPlayer>();
            if (offHand == null && aim.WeaponRenderer != null)
            {
                var go = new GameObject("Off Hand", typeof(SpriteRenderer));
                go.transform.SetParent(transform, false);
                offHand = go.GetComponent<SpriteRenderer>();
                offHand.sprite = aim.WeaponRenderer.sprite;
                offHand.sortingOrder = aim.WeaponRenderer.sortingOrder;
            }
        }
        public override void OnNetworkDespawn() { if (IsServer) health.Died -= TakeOffGloves; }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (tattoos == null || !tattoos.Leaping);

        private void Update()
        {
            if (IsServer && IsSpawned && (gloved.Value || hits.Value > 0) && Time.time - serverLastHit > gloveTimeout) TakeOffGloves();
            if (!IsOwner || !IsSpawned) return;
            var m = Mouse.current;
            if (m != null && m.leftButton.isPressed && !InputGate.Blocked && CanAct && Time.time >= nextPunch)
            {
                nextPunch = Time.time + Cd;
                PunchRpc(aim.AimDirection);
            }
        }

        [Rpc(SendTo.Server)]
        private void PunchRpc(Vector2 dir)
        {
            if (!CanAct || Time.time < serverNextPunch - 0.06f) return;
            serverNextPunch = Time.time + Cd;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            combo = Time.time - lastPunch > comboWindow ? 0 : combo + 1;
            lastPunch = Time.time;
            bool cross = combo % 3 == 2;
            float dmg = DamageFor(cross) * (gloved.Value ? gloveDamage : 1f);
            float knock = KnockFor(cross), reach = ReachNow, arc = ArcNow;

            bool hit = false;
            Vector2 center = aim.OrbitCenter;
            if (Form == Tattoos.Gorilla && cross)
            {
                hit = Slam(center + dir * (reach * 0.8f), dmg);
                Landed(hit, dir, cross);
                return;
            }
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(center, reach + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || target.Untargetable || !hitOnce.Add(target)) continue;
                Vector2 to = (Vector2)target.transform.position - center;
                if (to.sqrMagnitude > (reach + 0.35f) * (reach + 0.35f)) continue;
                if (to.sqrMagnitude > 0.09f && Vector2.Angle(dir, to) > arc * 0.5f) continue;
                Vector2 away = to.sqrMagnitude > 0.0001f ? to.normalized : dir;
                target.TakeDamage(dmg, away, OwnerClientId);
                if (knock > 0f)
                    target.GetComponent<Displacement>()?.Slide((Vector2)target.transform.position + away * knock, 0.15f);
                hit = true;
            }

            Landed(hit, dir, cross);
        }

        private void Landed(bool hit, Vector2 dir, bool cross)
        {
            if (hit) serverLastHit = Time.time;
            if (hit && !gloved.Value)
            {
                hits.Value++;
                if (hits.Value >= hitsForGloves) gloved.Value = true;
            }
            PunchedRpc(dir, cross, hit, combo % 2 == 0 ? 1 : -1);
        }

        // The gorilla's third hit: both fists come down on a spot in front of him; everyone around it is hit, pushed away
        // and thrown up for a moment
        private bool Slam(Vector2 at, float dmg)
        {
            bool hit = false;
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(at, gorillaSlamRadius + 0.35f, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || target.Untargetable || !hitOnce.Add(target)) continue;
                Vector2 away = (Vector2)target.transform.position - at;
                if (away.sqrMagnitude > gorillaSlamRadius * gorillaSlamRadius) continue;
                away = away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up;
                target.TakeDamage(dmg, away, OwnerClientId);
                target.GetComponent<StatusEffects>()?.Launch(gorillaSlamLaunch);
                if (gorillaCrossKnockback > 0f)
                    target.GetComponent<Displacement>()?.Slide((Vector2)target.transform.position + away * gorillaCrossKnockback, gorillaSlamLaunch);
                hit = true;
            }
            return hit;
        }

        [Rpc(SendTo.Everyone)]
        private void PunchedRpc(Vector2 dir, bool cross, bool hit, int side)
        {
            if (!IsOwner) aim.SetRemoteAim(dir);
            animStart = Time.time; animDir = dir; animCross = cross; animSide = side;
            if (hit) localLastHit = Time.time;
            animForm = Form;
            if (animForm == Tattoos.Tiger) ClawMarks(dir, cross, side);
            if (animForm == Tattoos.Gorilla) GorillaHit(dir, cross, hit);
            AudioManager.Play("swing", transform.position, cross ? 0.7f : 0.45f, animForm == Tattoos.Tiger ? 1.9f : animForm == Tattoos.Gorilla ? 0.7f : cross ? 1.1f : 1.5f, 0.1f);
            if (hit)
            {
                AudioManager.Play("club_hit", transform.position, cross ? 1f : 0.7f, cross ? 1.05f : 1.35f, 0.1f);
                if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(cross ? 0.15f : 0.06f);
            }
        }

        // Heavy: a deep thump, dust where the fist lands, a shockwave, and the screen shakes for everyone near.
        // The slam also cracks the floor.
        private void GorillaHit(Vector2 dir, bool slam, bool hit)
        {
            Vector2 at = aim.OrbitCenter + dir * (ReachNow * 0.8f);
            float size = slam ? gorillaSlamRadius : 0.8f;
            AudioManager.Play("club_hit", at, 1f, slam ? 0.45f : 0.6f, 0.05f);
            if (slam) { AudioManager.Play("stun", at, 0.9f, 0.6f, 0.05f); AudioManager.Play("driver", at, 0.5f, 0.55f, 0.05f); }
            else if (hit) AudioManager.Play("driver", at, 0.4f, 0.75f, 0.05f);

            var me = NetPlayer.Local;
            if (me != null && CameraRig.Instance != null)
            {
                float strength = slam ? 0.4f : hit ? 0.22f : 0.1f;
                float d = Vector2.Distance(me.transform.position, at);
                if (IsOwner) CameraRig.Instance.Shake(strength);
                else if (d < size * 4f) CameraRig.Instance.Shake(strength * 0.8f * (1f - d / (size * 4f)));
            }

            Fx(ring, at, new Color(1f, 0.9f, 0.65f, 0.85f), size * 0.5f, size * 2f, slam ? 0.35f : 0.22f, 9);
            if (slam)
            {
                Fx(ring, at, new Color(0.95f, 0.8f, 0.55f, 0.45f), size, size * 2.8f, 0.5f, 8);
                if (crack != null)
                {
                    float s = size * 2f / Mathf.Max(0.01f, crack.bounds.size.x) * 0.8f;
                    var c = Fx(crack, at, Color.white, s, s, 2f, -8);
                    if (c != null) c.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                }
            }
            if (smokeSprite != null)
            {
                int n = slam ? 10 : 5;
                for (int i = 0; i < n; i++)
                {
                    float a = (i + Random.Range(-0.3f, 0.3f)) * Mathf.PI * 2f / n;
                    Vector2 d2 = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    var puff = Fx(smokeSprite, at + d2 * 0.2f, Color.white, slam ? 1f : 0.6f, slam ? 2.2f : 1.3f, Random.Range(0.35f, 0.55f), 7);
                    if (puff != null) puff.AddComponent<SmokeDrift>().Begin(d2 * Random.Range(1.5f, 3f) * (slam ? 1.3f : 0.8f));
                }
            }
        }

        private static GameObject Fx(Sprite sprite, Vector2 at, Color color, float from, float to, float seconds, int order)
        {
            if (sprite == null) return null;
            var go = new GameObject("Gorilla FX", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, true);
            go.transform.position = at;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            go.AddComponent<FadeAway>().Begin(from, to, seconds);
            return go;
        }

        // Three white slashes across where the claws went, tilted the way the paw swept
        private void ClawMarks(Vector2 dir, bool big, int side)
        {
            if (clawSlashSprite == null) return;
            var go = new GameObject("Claw Slash", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, true);
            go.transform.position = aim.OrbitCenter + dir * (ReachNow * 0.7f);
            go.transform.rotation = Toward(dir);
            go.transform.localScale = new Vector3(1f, side > 0 ? 1f : -1f, 1f) * (big ? 1.6f : 1.2f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = clawSlashSprite;
            sr.sortingOrder = 7;
            if (gloved.Value) sr.color = new Color(0.85f, 0.9f, 1f);
            go.AddComponent<FadeOut>().seconds = 0.2f;
        }

        private void TakeOffGloves() { gloved.Value = false; hits.Value = 0; }
        /// <summary>Server: his form changed, so the 5-hit passive starts over.</summary>
        public void ResetPassive() { TakeOffGloves(); combo = 0; }
        public void ResetForMatch() { TakeOffGloves(); combo = 0; }

        // The fist (or glove) shoots out toward the aim, from one side then the other; a cross reaches further
        private void LateUpdate()
        {
            if (!IsSpawned || aim.Weapon == null) return;
            int look = Form * 2 + (gloved.Value ? 1 : 0);
            if (showing != look && aim.WeaponRenderer != null)
            {
                bool powered = gloved.Value && showing >= 0 && showing / 2 == Form;
                showing = look;
                aim.WeaponRenderer.sprite = Form == Tattoos.Tiger ? (gloved.Value ? silverPawSprite : pawSprite)
                    : Form == Tattoos.Gorilla ? (gloved.Value ? goldFistSprite : gorillaFistSprite)
                    : (gloved.Value ? gloveSprite : fistSprite);
                if (offHand != null) offHand.sprite = aim.WeaponRenderer.sprite;
                if (powered) AudioManager.Play("driver", transform.position, 0.6f, 1.6f, 0.05f);
            }
            // Gold fists glint: a short flash of the shine frame, the two hands a beat apart
            if (Form == Tattoos.Gorilla && gloved.Value && goldShineSprite != null && aim.WeaponRenderer != null)
            {
                float g = Time.time * 1.6f;
                aim.WeaponRenderer.sprite = g % 1f < 0.18f ? goldShineSprite : goldFistSprite;
                if (offHand != null) offHand.sprite = (g + 0.5f) % 1f < 0.18f ? goldShineSprite : goldFistSprite;
            }
            if (offHand == null) return;
            offHand.enabled = !health.IsDead && aim.WeaponRenderer != null && aim.WeaponRenderer.enabled;
            if (health.IsDead) return;

            // Two fists apart in front of him, each angled in toward a point ahead of his center
            Vector2 dir = aim.AimDirection;
            Vector2 across = new Vector2(-dir.y, dir.x) * (HandSpacing * (Form == Tattoos.Gorilla ? 1.1f : 1f));
            Vector2 guard = (Vector2)aim.Weapon.position - dir * 0.15f + (Form == Tattoos.Gorilla ? dir * gorillaHandOut : Vector2.zero);
            Vector2 target = guard + dir * AimPoint;
            Vector2 right = guard - across, left = guard + across;

            // The hand whose turn it is drives in toward that point and a little past it: right, left, right...
            // (a cross reaches further)
            float t = (Time.time - animStart) / (animForm == Tattoos.Tiger ? PunchTime * 1.4f : animForm == Tattoos.Gorilla ? PunchTime * 1.8f : PunchTime);
            if (t >= 0f && t <= 1f)
            {
                float k = Mathf.Sin(t * Mathf.PI);
                if (animForm == Tattoos.Tiger)
                {
                    // a swipe: the paw sweeps across in front of him, from its own side to the other
                    float ang = Mathf.Lerp(65f, -65f, t) * animSide;
                    Vector2 swept = guard + (Vector2)(Quaternion.Euler(0f, 0f, ang) * dir) * (AimPoint + (animCross ? 0.35f : 0.2f));
                    if (animSide > 0) right = Vector2.Lerp(right, swept, Mathf.Min(1f, k * 2f));
                    else left = Vector2.Lerp(left, swept, Mathf.Min(1f, k * 2f));
                }
                else if (animForm == Tattoos.Gorilla && animCross)
                {
                    // both fists, overhead and down onto the spot
                    Vector2 slam = target + dir * 0.45f;
                    right = Vector2.Lerp(right, slam - across * 0.3f, k);
                    left = Vector2.Lerp(left, slam + across * 0.3f, k);
                }
                else
                {
                    Vector2 hit = target + dir * (animCross ? 0.3f : animForm == Tattoos.Gorilla ? 0.35f : 0.05f);
                    if (animSide > 0) right = Vector2.Lerp(right, hit, k); else left = Vector2.Lerp(left, hit, k);
                }
            }
            Vector2 lift = tattoos != null ? (Vector2)tattoos.HopOffset : Vector2.zero;
            right += lift; left += lift;
            aim.Weapon.position = right;
            aim.Weapon.rotation = Toward(target - right);
            offHand.transform.position = left;
            offHand.transform.rotation = Toward(target - left);
            offHand.transform.localScale = aim.Weapon.localScale;
            offHand.flipY = aim.WeaponRenderer.flipY;

            // His player color outline, like the other hand's
            if (net != null && net.ColorIndex >= 0)
            {
                if (offOutline == null) { offOutline = SpriteOutline.Add(offHand, net.Color, true, 0.018f); outlineColor = net.Color; }
                else if (outlineColor != net.Color) { outlineColor = net.Color; offOutline.SetColor(net.Color); }
            }
        }

        private static Quaternion Toward(Vector2 v) => Quaternion.Euler(0f, 0f, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg);

        public void ResetCooldown() { nextPunch = 0f; serverNextPunch = 0f; }
    }
}
