using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Memo's Special (space): brings a mountain down at the cursor. Where it lands it does area damage and pushes
    /// everyone out, then stands for a while as a solid obstacle that blocks enemy projectiles and carries his verses
    /// through (see VerseKit).
    /// </summary>
    public class MountainCaster : NetworkBehaviour, ISkillCooldown, IResetCooldown
    {
        [SerializeField] private Sprite mountainSprite;
        [SerializeField] private Sprite circle;
        [Tooltip("The mountain after each hammer hit before it breaks.")]
        [SerializeField] private Sprite[] crackedSprites = new Sprite[2];
        [SerializeField] private float cooldown = 25f;
        [SerializeField] private float range = 8f;
        [SerializeField] private float fallTime = 0.6f;
        [SerializeField] private float life = 8f;
        [Tooltip("The solid part: nothing walks through it.")]
        [SerializeField] private float solidRadius = 1.1f;
        [SerializeField] private float blastRadius = 2.5f;
        [SerializeField] private float blastDamage = 40f;
        [Range(0f, 1f)] [SerializeField] private float edgeDamage = 0.5f;
        [Tooltip("Marx's hammer breaks a standing mountain after this many hits.")]
        [SerializeField] private int hitsToBreak = 3;

        private Health health;
        private StatusEffects status;
        private float readyAt, serverReadyAt;
        private readonly List<Collider2D> overlaps = new List<Collider2D>();
        private readonly HashSet<Health> hitOnce = new HashSet<Health>();
        private readonly List<Mountain> mine = new List<Mountain>();
        private uint nextId;

        public int HitsToBreak => hitsToBreak;

        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);
        public float Range => range;
        public float Life => life;
        public float BlastRadius => blastRadius;
        public float BlastDamage => blastDamage;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (!IsOwner || !IsSpawned || Keyboard.current == null || !Keyboard.current.spaceKey.wasPressedThisFrame || Time.time < readyAt || !CanAct) return;
            if (InputGate.Blocked || Camera.main == null || Mouse.current == null) return;
            readyAt = Time.time + cooldown;
            CastRpc(Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue()));
        }

        [Rpc(SendTo.Server)]
        private void CastRpc(Vector2 target)
        {
            if (!CanAct || Time.time < serverReadyAt - 0.2f) return;
            serverReadyAt = Time.time + cooldown;
            Vector2 from = transform.position;
            Vector2 at = from + Vector2.ClampMagnitude(target - from, range);
            if (Arena.Instance != null) at = Arena.Instance.Clamp(at, solidRadius + 0.3f);
            at = ZamzamWells.PushOut(CenterMirror.PushOut(at, solidRadius), solidRadius); // not on the center or a well
            if (Arena.Instance != null) at = Arena.Instance.Clamp(at, solidRadius + 0.3f);
            CastedRpc(at, NetworkManager.ServerTime.Time + fallTime, ++nextId);
        }

        [Rpc(SendTo.Everyone)]
        private void CastedRpc(Vector2 at, double landAt, uint id)
        {
            mine.RemoveAll(m => m == null);
            mine.Add(Mountain.Create(this, id, at, landAt, life, solidRadius, mountainSprite, circle));
            AudioManager.Play("special_throw", transform.position, 0.6f, 0.7f);
        }

        /// <summary>Server, when its copy lands: area damage falling off to the edge, and push the dummies out.</summary>
        public void ServerLanded(Mountain m)
        {
            if (TileWorld.Instance != null) TileWorld.Instance.Crush(m.Center, m.Radius); // Marx's fields and tracks under it are gone
            hitOnce.Clear();
            overlaps.Clear();
            Physics2D.OverlapCircle(m.Center, blastRadius, ContactFilter2D.noFilter, overlaps);
            foreach (var col in overlaps)
            {
                var target = col.GetComponentInParent<Health>();
                if (target == null || target == health || target.IsDead || !hitOnce.Add(target)) continue;
                Vector2 away = (Vector2)target.transform.position - m.Center;
                float dist = away.magnitude;
                float falloff = Mathf.Lerp(1f, edgeDamage, Mathf.Clamp01(dist / blastRadius));
                target.TakeDamage(blastDamage * falloff, dist > 0.01f ? away / dist : Vector2.down, OwnerClientId);
                if (target.GetComponent<NetPlayer>() == null) m.PushOut(target.GetComponent<Rigidbody2D>(), target.transform);
            }
        }

        /// <summary>Server: Marx's hammer hit one of these mountains (`hits` so far); it breaks at HitsToBreak.</summary>
        public void ServerHit(uint id, int hits) => HitRpc(id, (byte)hits);

        [Rpc(SendTo.Everyone)]
        private void HitRpc(uint id, byte hits)
        {
            foreach (var m in mine)
            {
                if (m == null || m.Id != id) continue;
                if (hits >= hitsToBreak) m.Crumble();
                else m.ShowHit(crackedSprites != null && crackedSprites.Length > 0 ? crackedSprites[Mathf.Clamp(hits - 1, 0, crackedSprites.Length - 1)] : null);
            }
        }

        public override void OnNetworkDespawn()
        {
            foreach (var m in mine) if (m != null) Destroy(m.gameObject);
            mine.Clear();
        }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }
    }
}
