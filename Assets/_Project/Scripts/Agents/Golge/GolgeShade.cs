using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// The half of Gölge the player is not playing right now. It does nothing: it stands where he left it, and anyone
    /// can hit it like a player. It is server-owned (like a training dummy), so every ability already works on it; Split
    /// moves it and trades health, burns and cooldowns with the played half when he switches. Killing it counts as a
    /// kill for the abilities that reward kills, but it is not a player, so it is not in the kill feed and does not
    /// count for the match.
    /// </summary>
    public class GolgeShade : NetworkBehaviour
    {
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private SpriteRenderer weapon;
        [SerializeField] private float weaponDistance = 0.6f;

        private readonly NetworkVariable<ulong> owner = new NetworkVariable<ulong>(ulong.MaxValue);
        private readonly NetworkVariable<bool> faceLeft = new NetworkVariable<bool>(false);

        public static readonly List<GolgeShade> All = new List<GolgeShade>();

        public Health Health { get; private set; }
        public StatusEffects Status { get; private set; }
        public Rigidbody2D Body2D { get; private set; }
        public ulong Owner => owner.Value;
        public bool Alive => IsSpawned && !Health.IsDead;

        private SpriteOutline[] outlines;
        private Collider2D col;
        private bool ignoring;

        // The owner sees it jump to where he just was at once, before the server's move arrives
        private Vector2 showAt;
        private float showUntil;
        private readonly Dictionary<Transform, Vector3> restLocal = new Dictionary<Transform, Vector3>();

        private void Awake()
        {
            Health = GetComponent<Health>();
            Status = GetComponent<StatusEffects>();
            Body2D = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();
        }

        private ulong initOwner = ulong.MaxValue;
        private bool initLeft;
        private readonly NetworkVariable<Vector2> bornFrom = new NetworkVariable<Vector2>();
        private readonly NetworkVariable<double> bornAt = new NetworkVariable<double>();
        private Vector2 initFrom;
        private const float EmergeSeconds = 0.22f;
        private float emergeStart = -1f;
        private Vector3 emergeShift;

        /// <summary>Server, before spawning: whose half this is, which way it faces, and where it comes out of (him).</summary>
        public void Init(ulong ownerId, bool left, Vector2 from)
        {
            initOwner = ownerId;
            initLeft = left;
            initFrom = from;
        }

        /// <summary>Server: face this way.</summary>
        public void Face(bool left) { if (IsServer) faceLeft.Value = left; }

        /// <summary>Server: jump to `pos` at once (not smoothed for the others).</summary>
        public void TeleportTo(Vector2 pos)
        {
            if (!IsServer) return;
            Body2D.linearVelocity = Vector2.zero;
            Body2D.position = pos;
            transform.position = pos;
            GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(pos, Quaternion.identity, transform.localScale);
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer && initOwner != ulong.MaxValue)
            {
                owner.Value = initOwner;
                faceLeft.Value = initLeft;
                bornFrom.Value = initFrom;
                bornAt.Value = NetworkManager.ServerTime.Time;
            }
            // it slides out of him (not for someone joining later)
            if (NetworkManager.ServerTime.Time - bornAt.Value < 0.4)
            {
                emergeShift = (Vector3)(bornFrom.Value - (Vector2)transform.position);
                emergeStart = Time.time;
                foreach (Transform child in transform) restLocal[child] = child.localPosition;
            }
            if (!IsServer) Body2D.bodyType = RigidbodyType2D.Kinematic; // the server moves it; everyone else sees it
            owner.OnValueChanged += (a, b) => Paint();
            Paint();
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            EndShow();
        }

        // The owner's outline color, and no bumping into his played half (they are the same mage)
        private void Paint()
        {
            if (owner.Value == ulong.MaxValue) return;
            var color = NetPlayer.ColorOf(owner.Value);
            if (outlines == null) outlines = new[] { SpriteOutline.Add(body, color, true, 0.035f), SpriteOutline.Add(weapon, color, true, 0.018f) };
            foreach (var o in outlines) o.SetColor(color);
        }

        private void Update()
        {
            if (!ignoring && col != null && owner.Value != ulong.MaxValue)
            {
                var played = NetPlayer.HealthOf(owner.Value);
                var playedCol = played != null ? played.GetComponent<Collider2D>() : null;
                if (playedCol != null) { Physics2D.IgnoreCollision(col, playedCol, true); ignoring = true; }
            }
            if (outlines != null && owner.Value != ulong.MaxValue) foreach (var o in outlines) o.SetColor(NetPlayer.ColorOf(owner.Value));
        }

        private void LateUpdate()
        {
            bool left = faceLeft.Value;
            body.flipX = left;
            weapon.flipY = left;
            weapon.transform.localPosition = new Vector3(left ? -weaponDistance : weaponDistance, 0.1f, 0f);
            weapon.transform.localRotation = Quaternion.Euler(0f, 0f, left ? 180f : 0f);

            if (emergeStart >= 0f)
            {
                float k = Mathf.Clamp01((Time.time - emergeStart) / EmergeSeconds);
                Vector3 off = emergeShift * (1f - k) * (1f - k); // fast out of him, settling at its spot
                foreach (var kv in restLocal) if (kv.Key != null) kv.Key.localPosition = kv.Value + off;
                if (k >= 1f) { emergeStart = -1f; EndShow(); }
                return;
            }
            if (showUntil <= 0f) return;
            Vector2 real = transform.position;
            if (Time.time >= showUntil || (real - showAt).sqrMagnitude < 0.04f) { EndShow(); return; }
            Vector3 shift = showAt - real;
            foreach (var kv in restLocal) if (kv.Key != null) kv.Key.localPosition = kv.Value + shift;
        }

        /// <summary>Owner only: draw it at `pos` until the server's move arrives (or `seconds` pass).</summary>
        public void ShowAt(Vector2 pos, float seconds)
        {
            EndShow();
            showAt = pos;
            showUntil = Time.time + seconds;
            foreach (Transform child in transform) restLocal[child] = child.localPosition;
        }

        private void EndShow()
        {
            foreach (var kv in restLocal) if (kv.Key != null) kv.Key.localPosition = kv.Value;
            restLocal.Clear();
            showUntil = 0f;
        }
    }
}
