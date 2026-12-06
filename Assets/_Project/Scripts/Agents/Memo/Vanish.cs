using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Memo's Secondary (right click): he disappears for a short time. Enemies cannot see him at all (sprite, held item,
    /// outline and health bar are hidden on their machines); he sees himself faded. Attacking or taking damage ends it.
    /// </summary>
    public class Vanish : NetworkBehaviour, ISkillCooldown
    {
        [SerializeField] private float duration = 2f;
        [SerializeField] private float cooldown = 8f;

        private readonly NetworkVariable<bool> invisible = new NetworkVariable<bool>(false);
        private Health health;
        private PlayerAim aim;
        private StatusEffects status;
        private float readyAt, serverReadyAt, serverEndsAt;
        private readonly List<Renderer> hidden = new List<Renderer>();
        private bool fadedSelf;

        public bool Invisible => invisible.Value;
        public float Duration => duration;
        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);

        private void Awake()
        {
            health = GetComponent<Health>();
            aim = GetComponent<PlayerAim>();
            status = GetComponent<StatusEffects>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) { health.Damaged += OnDamaged; health.Died += Break; }
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) { health.Damaged -= OnDamaged; health.Died -= Break; }
        }

        private void OnDamaged(float damage, Vector2 dir) => Break();

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.IsStunned);

        private void Update()
        {
            if (IsOwner && IsSpawned && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame
                && Time.time >= readyAt && CanAct && !CharacterSelect.IsOpen)
            {
                readyAt = Time.time + cooldown;
                VanishRpc();
            }
            if (IsServer && invisible.Value && Time.time >= serverEndsAt) invisible.Value = false;
        }

        [Rpc(SendTo.Server)]
        private void VanishRpc()
        {
            if (!CanAct || Time.time < serverReadyAt - 0.2f) return;
            serverReadyAt = Time.time + cooldown;
            serverEndsAt = Time.time + duration;
            invisible.Value = true;
            VanishedRpc();
        }

        [Rpc(SendTo.Everyone)]
        private void VanishedRpc() => AudioManager.Play("vanish", transform.position, IsOwner ? 0.8f : 0.4f);

        /// <summary>Server: end the invisibility (he attacked or got hit).</summary>
        public void Break() { if (IsServer && invisible.Value) invisible.Value = false; }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }

        private void LateUpdate()
        {
            bool on = IsSpawned && invisible.Value;
            if (IsOwner)
            {
                // He sees himself faded
                if (on || fadedSelf) SetAlpha(on ? 0.35f : 1f);
                fadedSelf = on;
                return;
            }

            if (on && hidden.Count == 0)
            {
                foreach (var r in GetComponentsInChildren<Renderer>())
                    if (r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            else if (!on && hidden.Count > 0 && !health.IsDead) // if he died hidden, everything comes back when he respawns
            {
                foreach (var r in hidden) if (r != null) r.enabled = true;
                hidden.Clear();
            }
        }

        private void SetAlpha(float a)
        {
            foreach (var sr in new[] { aim.Body, aim.WeaponRenderer })
            {
                if (sr == null) continue;
                var c = sr.color;
                sr.color = new Color(c.r, c.g, c.b, a);
            }
        }
    }
}
