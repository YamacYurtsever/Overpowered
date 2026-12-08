using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Gölge's Special (space). He splits into two mages: each gets half his max health and half the health he had,
    /// and each keeps its own cooldowns. Pressing it again switches to the other half, at once on his own screen. The
    /// half he is not playing (a GolgeShade) does nothing. The split lasts until one half dies: he carries on as the
    /// other with his full max health back but the same current health, and the Special goes on cooldown. If the half he
    /// is playing takes the killing hit, he carries on where the other half stands, and that half falls where he was.
    /// </summary>
    public class Split : NetworkBehaviour, ISkillCooldown, IResetCooldown, IMatchReset, ISkillIcon
    {
        [SerializeField] private GameObject shadePrefab;
        [SerializeField] private Sprite smokeSprite;
        [Tooltip("The Special's icon while split: press it to switch.")]
        [SerializeField] private Sprite switchIcon;
        [Tooltip("Starts when one half dies.")]
        [SerializeField] private float cooldown = 12f;
        [Tooltip("How far from him the other half appears.")]
        [SerializeField] private float gap = 1.2f;

        private readonly NetworkVariable<NetworkObjectReference> shadeRef = new NetworkVariable<NetworkObjectReference>();

        private Health health;
        private StatusEffects status;
        private PlayerAim aim;
        private NetPlayer net;
        private Displacement displacement;
        private GolgeBurn burn;
        private IHalfCooldown[] halves;
        private float readyAt, serverReadyAt;
        private GolgeShade serverShade;

        public float CooldownDuration => cooldown;
        public float CooldownRemaining => IsSplit ? 0f : Mathf.Max(0f, readyAt - Time.time);
        public Sprite Icon => IsSplit ? switchIcon : null;

        /// <summary>The other half, alive (null when he is not split).</summary>
        public GolgeShade Shade =>
            IsSpawned && NetworkManager != null && shadeRef.Value.TryGet(out var obj, NetworkManager) && obj != null && obj.TryGetComponent(out GolgeShade s) && s.Alive ? s : null;
        public bool IsSplit => Shade != null;
        public Health OtherHalfHealth => Shade != null ? Shade.Health : null;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
            aim = GetComponent<PlayerAim>();
            net = GetComponent<NetPlayer>();
            displacement = GetComponent<Displacement>();
            burn = GetComponent<GolgeBurn>();
            halves = GetComponents<IHalfCooldown>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) health.Died += OnDied;
        }

        public override void OnNetworkDespawn()
        {
            if (!IsServer) return;
            health.Died -= OnDied;
            RemoveShade(); // leaving, or picking another agent, takes the other half too
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        // ---------- owner: split, or switch ----------

        private void Update()
        {
            if (!IsOwner || !IsSpawned || Keyboard.current == null || !Keyboard.current.spaceKey.wasPressedThisFrame || InputGate.Blocked || !CanAct) return;
            var shade = Shade;
            if (shade == null)
            {
                if (Time.time >= readyAt) SplitRpc(aim.AimDirection);
                return;
            }
            if (displacement != null && displacement.Sliding) return; // not while being pulled or pushed
            SwitchLocally(shade);
        }

        // The owner moves at once; the server moves the other half and trades health and burns when the message arrives
        private void SwitchLocally(GolgeShade shade)
        {
            Vector2 mine = transform.position;
            Vector2 theirs = shade.transform.position;
            net.TeleportSelf(theirs);
            foreach (var h in halves) h.SwapOwnerHalves();
            SwapStatusesHere(shade);
            shade.ShowAt(mine, 0.6f);
            AudioManager.Play("dash", theirs, 0.5f, 1.6f, 0.05f);
            SwitchRpc(mine, aim.AimDirection.x < 0f);
        }

        private void SwapStatusesHere(GolgeShade shade)
        {
            status.SwapWith(shade.Status);
            PurpleFlame.Swap(transform, shade.transform, burn != null ? burn.Frames : null);
        }

        // ---------- server ----------

        [Rpc(SendTo.Server)]
        private void SplitRpc(Vector2 dir)
        {
            if (IsSplit || !CanAct || Time.time < serverReadyAt - 0.2f || shadePrefab == null) return;
            Vector2 me = transform.position;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            Vector2 at = FreeSpot(me - dir * gap, me);

            var go = Instantiate(shadePrefab, at, Quaternion.identity);
            var shade = go.GetComponent<GolgeShade>();
            shade.Init(OwnerClientId, dir.x < 0f);
            go.GetComponent<NetworkObject>().Spawn(true);
            serverShade = shade;
            shade.Health.Died += OnShadeDied;

            float half = health.BaseMax * 0.5f, now = health.Current * 0.5f;
            health.SetHealth(half, now);
            shade.Health.SetHealth(half, now);
            foreach (var h in halves) h.CopyToOtherHalf();
            health.SpareLethal = CarryOn;
            shadeRef.Value = go.GetComponent<NetworkObject>();
            SplitFxRpc(me, at);
        }

        [Rpc(SendTo.Server)]
        private void SwitchRpc(Vector2 mine, bool faceLeft)
        {
            var shade = Shade;
            if (shade == null || health.IsDead) return;
            if (Arena.Instance != null) mine = Arena.Instance.Clamp(mine, 0.35f);
            shade.TeleportTo(mine);
            shade.Face(faceLeft);
            float max = health.Max, mineNow = health.Current, theirsNow = shade.Health.Current, theirsMax = shade.Health.Max;
            health.SetHealth(theirsMax, theirsNow);
            shade.Health.SetHealth(max, mineNow);
            GolgeBurn.SwapServer(health, shade.Health);
            foreach (var h in halves) h.SwapServerHalves();
            SwappedRpc(shade.NetworkObject);
        }

        // Everyone but the owner (who already did it) trades the two bodies' stun, slow and flame
        [Rpc(SendTo.NotOwner)]
        private void SwappedRpc(NetworkObjectReference shadeObj)
        {
            if (shadeObj.TryGet(out var obj) && obj.TryGetComponent(out GolgeShade shade)) SwapStatusesHere(shade);
        }

        /// <summary>
        /// Server (Health.SpareLethal): the half he plays took a killing hit while the other is alive. He carries on as
        /// the other half: this body goes where it stands and takes its health (with his full max back), burns, stun and
        /// cooldowns, and the other half dies where he was, killed by the same attacker.
        /// </summary>
        private bool CarryOn(ulong attacker, Vector2 dir)
        {
            var shade = Shade;
            if (shade == null) return false;
            Vector2 mine = transform.position, theirs = shade.transform.position;
            health.SetHealth(health.BaseMax, shade.Health.Current);
            GolgeBurn.SwapServer(health, shade.Health);
            foreach (var h in halves) h.SwapServerHalves();
            CarriedOnRpc(shade.NetworkObject, theirs);
            shade.TeleportTo(mine);
            shade.Health.TakeDamage(1e9f, dir, attacker); // falls where he was; counts as a kill for kill rewards
            return true;
        }

        [Rpc(SendTo.Everyone)]
        private void CarriedOnRpc(NetworkObjectReference shadeObj, Vector2 theirs)
        {
            if (shadeObj.TryGet(out var obj) && obj.TryGetComponent(out GolgeShade shade)) SwapStatusesHere(shade);
            if (!IsOwner) return;
            net.TeleportSelf(theirs);
            foreach (var h in halves) h.SwapOwnerHalves();
        }

        // Server: either half died while split. The one left gets his full max back with the same current health.
        private void OnShadeDied()
        {
            if (serverShade == null) return;
            if (!health.IsDead) health.SetHealth(health.BaseMax, health.Current);
            EndSplit(true);
        }

        private void OnDied()
        {
            if (serverShade != null) EndSplit(false); // should not happen while split (the other half carries on), but never leave one behind
        }

        private void EndSplit(bool startCooldown)
        {
            var shade = serverShade;
            serverShade = null;
            health.SpareLethal = null;
            shadeRef.Value = default;
            if (shade != null)
            {
                shade.Health.Died -= OnShadeDied;
                if (shade.IsSpawned) StartCoroutine(DespawnLater(shade, shade.Health.IsDead ? 1.2f : 0f));
            }
            if (startCooldown) { serverReadyAt = Time.time + cooldown; CooldownRpc(); }
        }

        private System.Collections.IEnumerator DespawnLater(GolgeShade shade, float seconds)
        {
            if (seconds > 0f) yield return new WaitForSeconds(seconds);
            if (shade != null && shade.IsSpawned) shade.NetworkObject.Despawn(true);
        }

        private void RemoveShade()
        {
            if (serverShade == null) return;
            var shade = serverShade;
            serverShade = null;
            health.SpareLethal = null;
            shade.Health.Died -= OnShadeDied;
            if (shade.IsSpawned) shade.NetworkObject.Despawn(true);
            if (IsSpawned) shadeRef.Value = default;
        }

        [Rpc(SendTo.Owner)]
        private void CooldownRpc() => readyAt = Time.time + cooldown;

        // The nearest open spot to `want` (not in a wall, inside the arena); `fallback` if there is none close
        private Vector2 FreeSpot(Vector2 want, Vector2 fallback)
        {
            const float clearance = 0.38f;
            for (float r = 0f; r <= 3f; r += 0.25f)
            {
                int steps = r <= 0f ? 1 : Mathf.CeilToInt(r * 12f);
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    Vector2 q = want + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
                    if (Arena.Instance != null && Arena.Instance.Clamp(q, clearance) != q) continue;
                    if (IsFree(q, clearance)) return q;
                }
            }
            return fallback;
        }

        private bool IsFree(Vector2 p, float clearance)
        {
            foreach (var c in Physics2D.OverlapCircleAll(p, clearance))
                if (!c.isTrigger && !c.transform.IsChildOf(transform)) return false;
            return true;
        }

        // ---------- what everyone sees ----------

        [Rpc(SendTo.Everyone)]
        private void SplitFxRpc(Vector2 from, Vector2 to)
        {
            Puff(from);
            Puff(to);
            AudioManager.Play("vanish", from, 0.8f, 0.8f, 0.05f);
        }

        private void Puff(Vector2 at)
        {
            if (smokeSprite == null) return;
            var go = new GameObject("Split Smoke", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = at;
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = smokeSprite;
            sr.color = new Color(0.75f, 0.55f, 1f, 0.85f);
            sr.sortingOrder = 14;
            go.AddComponent<FadeAway>().Begin(1.2f, 2f, 0.45f);
        }

        public void ResetForMatch()
        {
            RemoveShade();
            serverReadyAt = 0f;
        }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }
    }
}
