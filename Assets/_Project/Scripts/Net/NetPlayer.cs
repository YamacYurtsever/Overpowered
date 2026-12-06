using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Per-player network wiring. The owning client moves its own player (owner-authoritative transform).
    /// Everyone else sees a puppet: no input, no physics, just interpolated position.
    /// </summary>
    public class NetPlayer : NetworkBehaviour
    {
        public static NetPlayer Local { get; private set; }
        public static readonly System.Collections.Generic.List<NetPlayer> All = new System.Collections.Generic.List<NetPlayer>();

        [Tooltip("Components that read local input or only make sense for the owner. Disabled on remote copies.")]
        [SerializeField] private Behaviour[] ownerOnly;
        [SerializeField] private Animator animator;

        private static readonly Vector2[] SpawnPoints =
        {
            new Vector2(-10f, -6f), new Vector2(10f, 6f), new Vector2(-10f, 6f), new Vector2(10f, -6f),
        };

        // The owner writes its aim direction, everyone else reads it to flip the body and swing the bag
        private readonly NetworkVariable<Vector2> aim = new NetworkVariable<Vector2>(
            Vector2.right, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // The server picks the final name (it adds a number when someone already has it)
        private readonly NetworkVariable<Unity.Collections.FixedString32Bytes> playerName = new NetworkVariable<Unity.Collections.FixedString32Bytes>(
            "", NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // True for someone who joined while a round was running: they watch until the next round
        private readonly NetworkVariable<bool> joinedLate = new NetworkVariable<bool>(false);

        // Which color from the palette this player has (the server hands out the lowest free one)
        private readonly NetworkVariable<int> colorIndex = new NetworkVariable<int>(-1);
        private SpriteOutline[] outlines;

        public int ColorIndex => colorIndex.Value;
        public Color Color => PlayerColors.Get(colorIndex.Value);

        /// <summary>The color for a player's cards and bags, by client id.</summary>
        public static Color ColorOf(ulong clientId)
        {
            foreach (var p in All) if (p.OwnerClientId == clientId) return p.Color;
            return PlayerColors.Neutral;
        }

        private int FreeColor()
        {
            for (int i = 0; i < PlayerColors.Palette.Length; i++)
            {
                bool used = false;
                foreach (var p in All) if (p != this && p.colorIndex.Value == i) used = true;
                if (!used) return i;
            }
            return (int)(OwnerClientId % (ulong)PlayerColors.Palette.Length);
        }

        private void ApplyColor()
        {
            if (outlines == null)
            {
                var aim = GetComponent<PlayerAim>();
                outlines = new[]
                {
                    SpriteOutline.Add(aim.Body, Color, true, 0.0625f),
                    SpriteOutline.Add(aim.WeaponRenderer, Color, true, 0.03f),
                };
            }
            foreach (var o in outlines) o.SetColor(Color);
        }

        public string Name => playerName.Value.IsEmpty ? "PLAYER " + (OwnerClientId + 1) : playerName.Value.ToString();
        public bool JoinedLate => joinedLate.Value;

        /// <summary>Server only.</summary>
        public void SetJoinedLate(bool late) { if (IsServer && joinedLate.Value != late) joinedLate.Value = late; }

        [Rpc(SendTo.Server)]
        private void SubmitNameRpc(Unity.Collections.FixedString32Bytes wanted)
        {
            string baseName = NetBootstrap.Clean(wanted.ToString());
            string name = baseName;
            for (int n = 2; IsTaken(name); n++)
            {
                string suffix = " " + n;
                name = (baseName.Length + suffix.Length > 12 ? baseName.Substring(0, 12 - suffix.Length) : baseName) + suffix;
            }
            playerName.Value = name;
        }

        private bool IsTaken(string name)
        {
            foreach (var p in All)
                if (p != this && string.Equals(p.playerName.Value.ToString(), name, System.StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private PlayerAim playerAim;

        private Vector2 SpawnPoint => SpawnPoints[(int)(OwnerClientId % (ulong)SpawnPoints.Length)];

        /// <summary>Server: tell the owner to move home, since the owner's client controls the position.</summary>
        public void RespawnAtSpawnPoint() => TeleportRpc(SpawnPoint);

        [Rpc(SendTo.Owner)]
        private void TeleportRpc(Vector2 position)
        {
            var rb = GetComponent<Rigidbody2D>();
            rb.linearVelocity = Vector2.zero;
            transform.position = position;
            rb.position = position;
            GetComponent<Unity.Netcode.Components.NetworkTransform>().Teleport(position, Quaternion.identity, transform.localScale);
        }
        private Vector3 lastPos;

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            if (IsServer)
            {
                GetComponent<Health>().Died += OnDied;
                colorIndex.Value = FreeColor();
            }
            colorIndex.OnValueChanged += (a, b) => ApplyColor();
            if (colorIndex.Value >= 0) ApplyColor();
            var rb = GetComponent<Rigidbody2D>();
            playerAim = GetComponent<PlayerAim>();
            playerAim.Remote = !IsOwner;
            foreach (var b in ownerOnly) if (b != null) b.enabled = IsOwner;

            if (IsOwner)
            {
                Local = this;
                SubmitNameRpc(NetBootstrap.LocalName);
                transform.position = SpawnPoint;
                if (CameraRig.Instance != null) CameraRig.Instance.SetTarget(transform);
                var bar = FindAnyObjectByType<SkillBar>();
                if (bar != null) bar.Bind(GetComponent<BagThrower>(), GetComponent<BagRecall>(), GetComponent<BagSpecial>());
            }
            else
            {
                rb.bodyType = RigidbodyType2D.Kinematic; // the owner's physics decides where this player is; the collider stays for hits and pickups
            }
            lastPos = transform.position;
        }

        private void OnDied()
        {
            MatchManager.Instance?.PlayerDied(this);
            StartCoroutine(RemoveCardsAfterDeath());
        }

        // A dead player's cards would only litter the arena, so they go a few seconds later (unless they are back by then)
        private System.Collections.IEnumerator RemoveCardsAfterDeath()
        {
            yield return new WaitForSeconds(3f);
            if (GetComponent<Health>().IsDead && CardWorld.Instance != null) CardWorld.Instance.RemoveOwnedBy(OwnerClientId);
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (IsServer)
            {
                GetComponent<Health>().Died -= OnDied;
                if (CardWorld.Instance != null && CardWorld.Instance.IsSpawned) CardWorld.Instance.RemoveOwnedBy(OwnerClientId);
            }
            if (Local == this) Local = null;
        }

        private void Update()
        {
            if (IsOwner)
            {
                if (aim.Value != playerAim.AimDirection) aim.Value = playerAim.AimDirection;
                return;
            }
            playerAim.SetRemoteAim(aim.Value);
            if (animator == null) return;
            // Remote players: drive the run animation from how far they moved.
            float speed = ((transform.position - lastPos) / Mathf.Max(Time.deltaTime, 0.0001f)).magnitude;
            animator.SetFloat("speed", speed > 0.2f ? 1f : 0f);
            lastPos = transform.position;
        }
    }
}
