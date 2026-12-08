using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Gölge's passive: his fireballs and fire zone set enemies on fire. A burn deals damage over time and lasts a few
    /// seconds; a new hit only starts it over (it does not stack). The server keeps the burns and deals the damage; every
    /// machine shows the purple flame. His abilities ask IsBurning to hit harder. Separate from Marx's burning fields.
    /// </summary>
    public class GolgeBurn : NetworkBehaviour, IMatchReset
    {
        [SerializeField] private Sprite[] flameFrames = new Sprite[2];
        [SerializeField] private float duration = 2f;
        [SerializeField] private float tickInterval = 0.5f;
        [SerializeField] private float tickDamage = 2.5f;

        private class Burn { public float until, nextTick; }

        private readonly Dictionary<Health, Burn> burns = new Dictionary<Health, Burn>();
        private readonly List<Health> keys = new List<Health>();

        public static readonly List<GolgeBurn> All = new List<GolgeBurn>();
        public float Duration => duration;
        public float TickInterval => tickInterval;
        public float TickDamage => tickDamage;
        public Sprite[] Frames => flameFrames;

        public override void OnNetworkSpawn() => All.Add(this);

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
            foreach (var h in burns.Keys) if (h != null) PurpleFlame.Set(h.transform, 0f, null);
            burns.Clear();
        }

        /// <summary>Server: true while anyone's Gölge burn is on this target.</summary>
        public static bool IsBurning(Health target)
        {
            if (target == null) return false;
            foreach (var b in All)
                if (b.burns.TryGetValue(target, out var burn) && Time.time < burn.until) return true;
            return false;
        }

        /// <summary>Server: set on fire, or start the burn over.</summary>
        public void Ignite(Health target)
        {
            if (!IsServer || target == null || target.IsDead || target.Untargetable) return;
            bool fresh = !burns.TryGetValue(target, out var burn) || Time.time >= burn.until;
            if (fresh) burn = burns[target] = new Burn { nextTick = Time.time + tickInterval };
            burn.until = Time.time + duration;
            FlameRpc(target.NetworkObject, duration, fresh);
        }

        /// <summary>Server: two bodies trade their burns (Gölge switching halves), on every Gölge's list.</summary>
        public static void SwapServer(Health a, Health b)
        {
            foreach (var kit in All)
            {
                bool hasA = kit.burns.TryGetValue(a, out var burnA), hasB = kit.burns.TryGetValue(b, out var burnB);
                kit.burns.Remove(a);
                kit.burns.Remove(b);
                if (hasA) kit.burns[b] = burnA;
                if (hasB) kit.burns[a] = burnB;
            }
        }

        private void Update()
        {
            if (!IsServer || burns.Count == 0) return;
            keys.Clear();
            keys.AddRange(burns.Keys);
            foreach (var h in keys)
            {
                var burn = burns[h];
                if (h == null || !h.IsSpawned || h.IsDead || Time.time >= burn.until)
                {
                    burns.Remove(h);
                    if (h != null && h.IsSpawned) FlameRpc(h.NetworkObject, 0f, false);
                    continue;
                }
                if (Time.time < burn.nextTick) continue;
                burn.nextTick += tickInterval;
                h.TakeDamage(tickDamage, Vector2.zero, OwnerClientId); // no direction: a burn does not push
            }
        }

        [Rpc(SendTo.Everyone)]
        private void FlameRpc(NetworkObjectReference target, float seconds, bool fresh)
        {
            if (!target.TryGet(out var obj)) return;
            PurpleFlame.Set(obj.transform, seconds, flameFrames);
            if (fresh && seconds > 0f) AudioManager.Play("fire", obj.transform.position, 0.45f, 1.35f, 0.1f);
        }

        public void ResetForMatch()
        {
            if (!IsServer) return;
            foreach (var h in burns.Keys) if (h != null && h.IsSpawned) FlameRpc(h.NetworkObject, 0f, false);
            burns.Clear();
        }
    }
}
