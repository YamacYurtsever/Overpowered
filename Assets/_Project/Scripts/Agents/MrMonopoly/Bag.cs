using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>What every machine needs to know about a bag (the card order itself stays on the server).</summary>
    public struct BagInfo : INetworkSerializable, IEquatable<BagInfo>
    {
        public int count, money, next;
        public bool hasBag;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref count); s.SerializeValue(ref money); s.SerializeValue(ref next); s.SerializeValue(ref hasBag);
        }

        public bool Equals(BagInfo o) => count == o.count && money == o.money && next == o.next && hasBag == o.hasBag;
    }

    /// <summary>
    /// Mr. Monopoly's bag, a queue of cards: throws take from the front, pickups go to the back.
    /// The starting order is fixed, ascending by value. Unbounded for now.
    /// The server owns the queue. Everyone sees count, money and the next card, so the bag can scale for all.
    /// </summary>
    public class Bag : NetworkBehaviour, IMatchReset
    {
        [SerializeField] private int startPerValue = 2;

        private readonly Queue<int> cards = new Queue<int>();
        private readonly NetworkVariable<BagInfo> info = new NetworkVariable<BagInfo>(new BagInfo { hasBag = true });
        private Health health;

        /// <summary>False while the bag is away after a Special. No throwing, recalling or picking up then.</summary>
        public bool HasBag => info.Value.hasBag;
        public int Count => info.Value.count;
        public int Money => info.Value.money;
        /// <summary>Value of the card the next throw will use, or 0 when the bag is empty.</summary>
        public int NextValue => info.Value.next;
        /// <summary>How many cards the bag starts with. Also the most it keeps after a Special.</summary>
        public int StartCount => startPerValue * CardValues.All.Length;
        public event Action Changed;

        private void Awake() => health = GetComponent<Health>();

        public override void OnNetworkSpawn()
        {
            info.OnValueChanged += OnInfo;
            if (health != null) health.Revived += OnRevived;
            if (IsServer) ResetToStart();
        }

        public override void OnNetworkDespawn()
        {
            info.OnValueChanged -= OnInfo;
            if (health != null) health.Revived -= OnRevived;
        }

        private void OnInfo(BagInfo a, BagInfo b) => Changed?.Invoke();
        private void OnRevived() { if (IsServer) ResetToStart(); }

        private void Publish(bool hasBag)
        {
            int money = 0;
            foreach (int v in cards) money += v;
            info.Value = new BagInfo { count = cards.Count, money = money, next = cards.Count > 0 ? cards.Peek() : 0, hasBag = hasBag };
        }

        // Everything below changes the bag, so it only works on the server.

        public void ResetForMatch() => ResetToStart();

        public void ResetToStart()
        {
            if (!IsServer) return;
            cards.Clear();
            foreach (int v in CardValues.All)
                for (int i = 0; i < startPerValue; i++) cards.Enqueue(v);
            Publish(true);
        }

        /// <summary>The bag leaves (thrown by the Special). Returns what was in it, in queue order, so it can come back unchanged.</summary>
        public int[] TakeAll()
        {
            if (!IsServer) return new int[0];
            var contents = cards.ToArray();
            cards.Clear();
            Publish(false);
            return contents;
        }

        /// <summary>The `keep` most valuable cards, in ascending order like a fresh bag. The rest are spent.</summary>
        public static int[] KeepBest(int[] contents, int keep)
        {
            var sorted = new List<int>(contents);
            sorted.Sort((a, b) => b.CompareTo(a));
            if (sorted.Count > keep) sorted.RemoveRange(keep, sorted.Count - keep);
            sorted.Reverse();
            return sorted.ToArray();
        }

        /// <summary>The bag comes back holding exactly `contents`.</summary>
        public void GiveBack(int[] contents)
        {
            if (!IsServer) return;
            cards.Clear();
            foreach (int v in contents) cards.Enqueue(v);
            Publish(true);
        }

        /// <summary>Puts a card at the back of the queue.</summary>
        public void Add(int value)
        {
            if (!IsServer || !info.Value.hasBag) return;
            cards.Enqueue(value);
            Publish(true);
        }

        /// <summary>Takes the card at the front of the queue.</summary>
        public bool TryTakeNext(out int value)
        {
            value = 0;
            if (!IsServer || !info.Value.hasBag || cards.Count == 0) return false;
            value = cards.Dequeue();
            Publish(true);
            return true;
        }
    }
}
