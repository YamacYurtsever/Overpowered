using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Ada's passive: she starts every match and every life riding her labrador. Standing still for a few seconds (throwing is fine) brings her labrador and she rides it (not while the big labrador of her Special is out: it is the same dog): faster,
    /// with all her skills. The first hit of any kind is taken by the dog instead of her, and it leaves; then standing
    /// still brings it back. Her own machine notices the waiting (it moves her); the server decides the hit.
    /// AdaLab draws it under her.
    /// </summary>
    public class AdaMount : NetworkBehaviour, IMatchReset
    {
        [SerializeField] private float waitSeconds = 3f;
        [SerializeField] private float speedFactor = 1.4f;

        private readonly NetworkVariable<bool> mounted = new NetworkVariable<bool>(false);

        private Health health;
        private PlayerController move;
        private Rigidbody2D rb;
        private AdaLab lab;
        private float stillFor;
        private bool asked;

        public bool Mounted => mounted.Value;
        public float WaitSeconds => waitSeconds;
        public float SpeedFactor => speedFactor;
        /// <summary>Owner: how long until the dog comes (0 while riding it).</summary>
        public float WaitLeft => mounted.Value ? 0f : Mathf.Max(0f, waitSeconds - stillFor);

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            rb = GetComponent<Rigidbody2D>();
            lab = GetComponent<AdaLab>();
        }

        public override void OnNetworkSpawn()
        {
            mounted.OnValueChanged += OnMountedChanged;
            if (!IsServer) return;
            health.BlockHit = TakeHit;
            health.Died += Dismount;
            health.Revived += Mount;
            mounted.Value = true; // she comes into the game riding it
        }

        /// <summary>Server: she starts every match, and every life, on her dog.</summary>
        public void ResetForMatch() => Mount();

        private void Mount()
        {
            if (!IsServer || health.IsDead || (lab != null && (lab.Riding || lab.LabOut || lab.Dropping))) return;
            mounted.Value = true;
        }

        public override void OnNetworkDespawn()
        {
            mounted.OnValueChanged -= OnMountedChanged;
            if (!IsServer) return;
            health.BlockHit = null;
            health.Died -= Dismount;
            health.Revived -= Mount;
        }

        private void OnMountedChanged(bool was, bool now)
        {
            stillFor = 0f;
            asked = false;
            if (was && !now) Poof();
        }

        // ---------- owner: the wait, and the speed ----------

        private void Update()
        {
            if (!IsOwner || !IsSpawned) return;
            move.SpeedMultiplier = mounted.Value ? speedFactor : 1f;
            bool still = move.MoveInput.sqrMagnitude < 0.01f && rb.linearVelocity.sqrMagnitude < 0.04f;
            if (mounted.Value || health.IsDead || (lab != null && (lab.Riding || lab.LabOut || lab.Dropping)) || !still || MatchManager.Locked) { stillFor = 0f; return; }
            stillFor += Time.deltaTime;
            if (stillFor >= waitSeconds && !asked) { asked = true; MountRpc(); }
        }

        [Rpc(SendTo.Server)]
        private void MountRpc()
        {
            if (health.IsDead || mounted.Value || (lab != null && (lab.Riding || lab.LabOut || lab.Dropping))) { RefusedRpc(); return; }
            mounted.Value = true;
            CameRpc(transform.position);
        }

        [Rpc(SendTo.Owner)]
        private void RefusedRpc() { asked = false; stillFor = 0f; }

        /// <summary>Server: the dog leaves (her Special, going into the big labrador, death).</summary>
        public void Dismount() { if (IsServer && mounted.Value) mounted.Value = false; }

        // Server: the first hit of anything is the dog's
        private bool TakeHit(ulong attacker)
        {
            if (!mounted.Value) return false;
            mounted.Value = false;
            TookHitRpc(transform.position);
            return true;
        }

        // ---------- every machine: what it looks and sounds like ----------

        [Rpc(SendTo.Everyone)]
        private void CameRpc(Vector2 at) => AudioManager.Play("woof", at, 0.35f, 1.25f, 0.05f);

        [Rpc(SendTo.Everyone)]
        private void TookHitRpc(Vector2 at) => AudioManager.Play("yip", at, 0.5f, 0.75f, 0.05f); // a yelp

        private void Poof()
        {
            if (lab != null) lab.MountPoof();
        }
    }
}
