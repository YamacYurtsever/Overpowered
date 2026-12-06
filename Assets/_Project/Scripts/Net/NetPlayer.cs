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

        private readonly NetworkVariable<Unity.Collections.FixedString32Bytes> playerName = new NetworkVariable<Unity.Collections.FixedString32Bytes>(
            "PLAYER", NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        public string Name => playerName.Value.ToString();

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
            if (IsServer) GetComponent<Health>().Died += OnDied;
            var rb = GetComponent<Rigidbody2D>();
            playerAim = GetComponent<PlayerAim>();
            playerAim.Remote = !IsOwner;
            foreach (var b in ownerOnly) if (b != null) b.enabled = IsOwner;

            if (IsOwner)
            {
                Local = this;
                playerName.Value = NetBootstrap.LocalName;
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

        private void OnDied() => MatchManager.Instance?.PlayerDied(this);

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            if (IsServer) GetComponent<Health>().Died -= OnDied;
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
