using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Ada's Secondary (hold right click): she stands still and calls brown toy poodles, one at a time on a loop, until
    /// she lets go or the hold runs out. While calling she takes less damage but cannot move or do anything else; letting
    /// go early stops it. The cooldown starts when the call ends. Each poodle is an AdaDog that stays until killed; past
    /// the limit the oldest goes. While she is inside the big labrador, right click leaps instead (AdaLab).
    /// </summary>
    public class AdaPoodles : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset, ISkillIcon, ISkillAvailable
    {
        [SerializeField] private GameObject poodlePrefab;
        [SerializeField] private Sprite ring;
        [Tooltip("Her calling animation (a whistle and a wave), shown while she holds.")]
        [SerializeField] private Sprite[] callFrames = new Sprite[0];
        [SerializeField] private Sprite note;
        [SerializeField] private float cooldown = 8f;
        [SerializeField] private float maxHold = 2.4f;
        [SerializeField] private float interval = 0.6f;
        [Tooltip("At most this many (M, A, R and S): past it the oldest goes and the new one takes its letter.")]
        [SerializeField] private int maxPoodles = 4;
        [Range(0f, 1f)] [SerializeField] private float damageTaken = 0.5f;

        private readonly NetworkVariable<bool> channeling = new NetworkVariable<bool>(false);
        private readonly List<AdaDog> poodles = new List<AdaDog>();

        private Health health;
        private StatusEffects status;
        private PlayerController move;
        private Rigidbody2D rb;
        private AdaLab lab;
        private float readyAt, serverReadyAt, holdStart, serverStart, nextSpawnAt;
        private int called;
        private bool holding;

        // every machine: the calling look
        private PlayerAim aim;
        private float shownSince = -1f, nextNoteAt, noteSide = 1f;
        private Transform bar, barFill;
        private const float BarWidth = 1.1f, BarHeight = 0.13f, BarY = 0.95f;

        /// <summary>True while she is calling (every machine).</summary>
        public bool Channeling => channeling.Value || holding;
        public float CooldownDuration => lab != null && lab.Riding ? lab.LeapCooldown : cooldown;
        public float CooldownRemaining => lab != null && lab.Riding ? lab.LeapRemaining : Mathf.Max(0f, readyAt - Time.time);
        public Sprite Icon => lab != null && lab.Riding ? lab.LeapIcon : null;
        public bool Available => (lab != null && lab.Riding) || !holding;
        public float MaxHold => maxHold;
        /// <summary>Poodles one full hold calls: one each interval, the last as the hold ends.</summary>
        public int Calls => Mathf.Max(1, Mathf.FloorToInt(maxHold / interval + 0.001f));
        /// <summary>How long a full hold lasts: until the last poodle comes.</summary>
        public float HoldTime => Calls * interval;
        public float Interval => interval;
        public int MaxPoodles => maxPoodles;
        public float DamageTaken => damageTaken;
        public float Cooldown => cooldown;
        /// <summary>Every machine: how many of her poodles are out.</summary>
        public int Count { get { int n = 0; foreach (var d in AdaDog.All) if (d.Owner == OwnerClientId && !d.Big && !d.Health.IsDead) n++; return n; } }

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            move = GetComponent<PlayerController>();
            rb = GetComponent<Rigidbody2D>();
            lab = GetComponent<AdaLab>();
            aim = GetComponent<PlayerAim>();
        }

        public override void OnNetworkSpawn() => channeling.OnValueChanged += OnChannelChanged;

        // Everyone else hears her whistle when the call starts (her own machine already did)
        private void OnChannelChanged(bool was, bool now) { if (now && !IsOwner) Whistle(); }

        private void Whistle() => AudioManager.Play("whistle", transform.position, 0.5f, 1f, 0.06f);

        private bool CanStart => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities) && (lab == null || (!lab.Riding && !lab.Dropping));

        // ---------- owner: hold to call ----------

        private void Update()
        {
            if (IsServer) ServerTick();
            if (!IsOwner || !IsSpawned) return;
            var m = Mouse.current;
            if (!holding)
            {
                if (m != null && m.rightButton.wasPressedThisFrame && Time.time >= readyAt && CanStart && !InputGate.Blocked)
                {
                    holding = true;
                    holdStart = Time.time;
                    move.Frozen = true;
                    rb.linearVelocity = Vector2.zero;
                    Whistle();
                    StartRpc();
                }
                return;
            }
            rb.linearVelocity = Vector2.zero;
            bool stop = m == null || !m.rightButton.isPressed || Time.time - holdStart >= HoldTime + 0.4f || health.IsDead || (status != null && status.IsStunned);
            if (stop) StopHolding(true);
        }

        // Owner: the call ends. No cooldown if no poodle came (she let go too early): it needs at least one.
        // Her machine guesses from how long she held; the server's answer (EndedRpc) settles it.
        private void StopHolding(bool tellServer)
        {
            if (!holding) return;
            holding = false;
            move.Frozen = false;
            readyAt = Time.time - holdStart >= interval ? Time.time + cooldown : 0f;
            if (tellServer) StopRpc();
        }

        [Rpc(SendTo.Server)]
        private void StartRpc()
        {
            if (!CanStart || channeling.Value || Time.time < serverReadyAt - 0.2f) { EndedRpc(false); return; }
            channeling.Value = true;
            serverStart = Time.time;
            nextSpawnAt = Time.time + interval; // the first comes after one interval
            called = 0;
            health.DamageTaken = damageTaken;
        }

        [Rpc(SendTo.Server)]
        private void StopRpc() => EndChannel();

        // Server: the call ends (she let go, the hold ran out, a stun, death). The cooldown only starts if a poodle came.
        private void EndChannel()
        {
            if (!channeling.Value) return;
            channeling.Value = false;
            health.DamageTaken = 1f;
            serverReadyAt = called > 0 ? Time.time + cooldown : 0f;
            EndedRpc(called > 0);
        }

        [Rpc(SendTo.Owner)]
        private void EndedRpc(bool cooling)
        {
            StopHolding(false);
            readyAt = cooling ? Time.time + cooldown : 0f;
        }

        private void ServerTick()
        {
            if (!channeling.Value) return;
            if (health.IsDead || (status != null && status.IsStunned) || MatchManager.Locked || Time.time - serverStart > HoldTime + 0.5f) { EndChannel(); return; }
            if (Time.time < nextSpawnAt) return;
            nextSpawnAt += interval;
            Spawn();
            if (++called >= Calls) EndChannel(); // the last one: the call is over
        }

        private void Spawn()
        {
            if (poodlePrefab == null) return;
            Vector2 at = FreeSpotNear((Vector2)transform.position + Random.insideUnitCircle.normalized * 0.9f);
            poodles.RemoveAll(p => p == null || !p.IsSpawned || p.Health.IsDead);
            while (poodles.Count >= maxPoodles) { var old = poodles[0]; poodles.RemoveAt(0); if (old != null) old.Remove(); } // the oldest goes
            var go = Instantiate(poodlePrefab, at, Quaternion.identity);
            var dog = go.GetComponent<AdaDog>();
            dog.Init(OwnerClientId, FreeLetter());
            go.GetComponent<NetworkObject>().Spawn(true);
            poodles.Add(dog);
            CalledRpc(at);
        }

        // The first of M, A, R, S that no poodle of hers has now
        private int FreeLetter()
        {
            for (int i = 0; i < maxPoodles; i++)
            {
                bool taken = false;
                foreach (var p in poodles) if (p != null && p.Variant == i) taken = true;
                if (!taken) return i;
            }
            return 0;
        }

        private static Vector2 FreeSpotNear(Vector2 p)
        {
            if (Arena.Instance != null) p = Arena.Instance.Clamp(p, 0.4f);
            for (float d = 0f; d <= 2f; d += 0.3f)
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.PI / 4f;
                    Vector2 q = p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * d;
                    bool free = true;
                    foreach (var c in Physics2D.OverlapCircleAll(q, 0.3f))
                        if (!c.isTrigger && c.attachedRigidbody == null) { free = false; break; }
                    if (free) return q;
                    if (d == 0f) break;
                }
            return p;
        }

        [Rpc(SendTo.Everyone)]
        private void CalledRpc(Vector2 at)
        {
            if (ring != null) FxPop.Spawn(at, new[] { ring }, new Color(0.85f, 0.6f, 0.4f, 0.8f), 9, 0.4f, 1.1f, 0.25f);
            AudioManager.Play("yip", at, 0.4f, 1f, 0.12f);
        }

        /// <summary>Server: every poodle of hers goes (a new match, she changes agent or leaves).</summary>
        public void RemoveAll()
        {
            if (!IsServer) return;
            foreach (var p in poodles) if (p != null) p.Remove();
            poodles.Clear();
        }

        // ---------- every machine: her calling animation, music notes and the charge bar ----------

        private void LateUpdate()
        {
            bool show = Channeling && !health.IsDead && (lab == null || !lab.Riding);
            if (!show)
            {
                shownSince = -1f;
                if (bar != null) bar.gameObject.SetActive(false);
                return;
            }
            if (shownSince < 0f) { shownSince = Time.time; nextNoteAt = Time.time + 0.1f; }
            float t = Time.time - shownSince;
            var body = aim != null ? aim.Body : null;
            if (body != null && callFrames != null && callFrames.Length > 0) body.sprite = callFrames[(int)(t * 7f) % callFrames.Length];
            if (Time.time >= nextNoteAt && note != null)
            {
                nextNoteAt = Time.time + 0.35f;
                var go = new GameObject("Note", typeof(SpriteRenderer), typeof(FloatingNote));
                go.transform.SetParent(SceneContainers.Fx, false);
                noteSide = -noteSide; // beside her head, one side then the other
                go.transform.position = transform.position + new Vector3(noteSide * Random.Range(0.45f, 0.6f), 0.3f, 0f);
                var sr = go.GetComponent<SpriteRenderer>();
                sr.sprite = note;
                sr.sortingOrder = 24;
            }
            ShowBar(Mathf.Clamp01(t / HoldTime));
        }

        private void ShowBar(float k)
        {
            if (bar == null) BuildBar();
            bar.gameObject.SetActive(true);
            barFill.localScale = new Vector3(BarWidth * k, BarHeight, 1f);
        }

        private void BuildBar()
        {
            bar = new GameObject("Call Bar").transform;
            bar.SetParent(transform, false);
            bar.localPosition = new Vector3(0f, BarY, 0f);
            Piece("Border", new Color(0f, 0f, 0f, 0.85f), 20, -BarWidth * 0.5f - 0.04f, BarWidth + 0.08f, BarHeight + 0.08f);
            Piece("Back", new Color(0.22f, 0.16f, 0.12f, 1f), 21, -BarWidth * 0.5f, BarWidth, BarHeight);
            barFill = Piece("Fill", new Color(0.86f, 0.6f, 0.36f, 1f), 22, -BarWidth * 0.5f, 0f, BarHeight);
            // a tick where each poodle comes
            for (int i = 1; i < Calls; i++) // the last poodle comes as the bar fills
                Piece("Tick", new Color(0.1f, 0.06f, 0.04f, 0.9f), 23, -BarWidth * 0.5f + BarWidth * i / Calls - 0.02f, 0.04f, BarHeight);
        }

        private Transform Piece(string name, Color color, int order, float x, float w, float h)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(bar, false);
            go.transform.localPosition = new Vector3(x, 0f, 0f);
            go.transform.localScale = new Vector3(w, h, 1f);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = DummyAI.Square; // anchored on its left edge
            sr.color = color;
            sr.sortingOrder = order;
            return go.transform;
        }

        public override void OnNetworkDespawn()
        {
            channeling.OnValueChanged -= OnChannelChanged;
            if (IsServer) { RemoveAll(); health.DamageTaken = 1f; }
            if (holding && move != null) move.Frozen = false;
            holding = false;
        }

        public void ResetCooldown() { readyAt = serverReadyAt = 0f; }

        public void ResetForMatch()
        {
            if (!IsServer) return;
            EndChannel();
            RemoveAll();
        }
    }
}
