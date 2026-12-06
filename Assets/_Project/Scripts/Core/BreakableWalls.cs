using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    public struct WallDamage : INetworkSerializable, IEquatable<WallDamage>
    {
        public short x, y;
        public byte hits;

        public Vector2Int Cell => new Vector2Int(x, y);

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref x); s.SerializeValue(ref y); s.SerializeValue(ref hits);
        }

        public bool Equals(WallDamage o) => x == o.x && y == o.y && hits == o.hits;
    }

    /// <summary>
    /// The inner walls are made of 1 by 1 blocks that Marx's hammer can break (the border walls cannot). The server
    /// owns the list of damaged blocks and everyone applies it, so late joiners see the same holes. A broken block is
    /// plain floor: anyone walks and shoots through it, and Marx can build on it. Broken blocks come back only when a
    /// new match starts.
    /// </summary>
    public class BreakableWalls : NetworkBehaviour
    {
        public static BreakableWalls Instance { get; private set; }

        [SerializeField] private int hitsToBreak = 3;
        [Tooltip("Cracks shown as a block takes hits, one per stage.")]
        [SerializeField] private Sprite[] cracks = new Sprite[2];
        [SerializeField] private Sprite ring;

        private NetworkList<WallDamage> damage;

        public int HitsToBreak => hitsToBreak;

        public int BrokenCount
        {
            get
            {
                int n = 0;
                foreach (var d in damage) if (d.hits >= hitsToBreak) n++;
                return n;
            }
        }

        private void Awake()
        {
            Instance = this;
            damage = new NetworkList<WallDamage>();
        }

        public override void OnNetworkSpawn()
        {
            damage.OnListChanged += OnListChanged;
            ApplyAll();
        }

        public override void OnNetworkDespawn()
        {
            damage.OnListChanged -= OnListChanged;
            foreach (var b in WallBlock.All.Values) b.Restore();
        }

        /// <summary>Server: a hammer hit on the block at `cell`. Returns true if there was a standing block to hit.</summary>
        public bool Hit(Vector2Int cell)
        {
            if (!IsServer || !WallBlock.All.TryGetValue(cell, out var block) || block.Broken) return false;
            for (int i = 0; i < damage.Count; i++)
            {
                if (damage[i].Cell != cell) continue;
                var d = damage[i];
                d.hits = (byte)Mathf.Min(255, d.hits + 1);
                damage[i] = d;
                return true;
            }
            damage.Add(new WallDamage { x = (short)cell.x, y = (short)cell.y, hits = 1 });
            return true;
        }

        /// <summary>Server: every wall stands again (a new match).</summary>
        public void Clear() { if (IsServer) damage.Clear(); }

        private void OnListChanged(NetworkListEvent<WallDamage> e)
        {
            switch (e.Type)
            {
                case NetworkListEvent<WallDamage>.EventType.Add:
                case NetworkListEvent<WallDamage>.EventType.Insert:
                case NetworkListEvent<WallDamage>.EventType.Value:
                    Apply(e.Value, true);
                    break;
                case NetworkListEvent<WallDamage>.EventType.Remove:
                case NetworkListEvent<WallDamage>.EventType.RemoveAt:
                    if (WallBlock.All.TryGetValue(e.Value.Cell, out var b)) b.Restore();
                    break;
                default:
                    ApplyAll();
                    break;
            }
        }

        private void ApplyAll()
        {
            foreach (var b in WallBlock.All.Values) b.Restore();
            foreach (var d in damage) Apply(d, false);
        }

        private void Apply(WallDamage d, bool fx)
        {
            if (!WallBlock.All.TryGetValue(d.Cell, out var block)) return;
            if (d.hits >= hitsToBreak) block.Break(fx, ring);
            else block.Crack(cracks.Length > 0 ? cracks[Mathf.Clamp(d.hits - 1, 0, cracks.Length - 1)] : null, fx);
        }
    }
}
