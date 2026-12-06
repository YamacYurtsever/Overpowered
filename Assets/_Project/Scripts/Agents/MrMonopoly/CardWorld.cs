using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    public struct GroundCardData : INetworkSerializable, IEquatable<GroundCardData>
    {
        public uint id;
        public ulong owner;
        public int value;
        public Vector2 position;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref id); s.SerializeValue(ref owner); s.SerializeValue(ref value); s.SerializeValue(ref position);
        }

        public bool Equals(GroundCardData o) => id == o.id;
    }

    /// <summary>
    /// The cards lying on the floor. The server owns the list and everyone draws it, so late joiners get every card.
    /// There is deliberately no cap on the number of cards.
    /// </summary>
    public class CardWorld : NetworkBehaviour
    {
        public static CardWorld Instance { get; private set; }

        [SerializeField] private GroundCard groundPrefab;
        [SerializeField] private CardSet cardSet;

        private NetworkList<GroundCardData> cards;
        private readonly Dictionary<uint, GroundCard> visuals = new Dictionary<uint, GroundCard>();
        private uint nextId;

        public CardSet CardSet => cardSet;

        private void Awake()
        {
            Instance = this;
            cards = new NetworkList<GroundCardData>();
        }

        public override void OnNetworkSpawn()
        {
            cards.OnListChanged += OnListChanged;
            foreach (var c in cards) CreateVisual(c, false);
        }

        public override void OnNetworkDespawn()
        {
            cards.OnListChanged -= OnListChanged;
            foreach (var v in visuals.Values) if (v != null) Destroy(v.gameObject);
            visuals.Clear();
        }

        /// <summary>Server: a card lands on the floor.</summary>
        public void Add(int value, Vector2 position, ulong owner)
        {
            if (!IsServer) return;
            cards.Add(new GroundCardData { id = ++nextId, owner = owner, value = value, position = position });
        }

        /// <summary>Server: a player left or died, so their cards go.</summary>
        public void RemoveOwnedBy(ulong owner)
        {
            if (!IsServer) return;
            for (int i = cards.Count - 1; i >= 0; i--)
                if (cards[i].owner == owner) cards.RemoveAt(i);
        }

        /// <summary>Server: clears the floor (new match).</summary>
        public void Clear()
        {
            if (IsServer) cards.Clear();
        }

        /// <summary>Server: a card was picked up.</summary>
        public void Remove(uint id)
        {
            if (!IsServer) return;
            for (int i = 0; i < cards.Count; i++)
                if (cards[i].id == id) { cards.RemoveAt(i); return; }
        }

        private void OnListChanged(NetworkListEvent<GroundCardData> e)
        {
            switch (e.Type)
            {
                case NetworkListEvent<GroundCardData>.EventType.Add:
                case NetworkListEvent<GroundCardData>.EventType.Insert:
                    CreateVisual(e.Value, true);
                    break;
                case NetworkListEvent<GroundCardData>.EventType.Remove:
                case NetworkListEvent<GroundCardData>.EventType.RemoveAt:
                    DestroyVisual(e.Value.id);
                    break;
                default: // Clear or Full: rebuild from the list
                    foreach (var v in visuals.Values) if (v != null) Destroy(v.gameObject);
                    visuals.Clear();
                    foreach (var c in cards) CreateVisual(c, false);
                    break;
            }
        }

        private void CreateVisual(GroundCardData d, bool pop)
        {
            if (visuals.ContainsKey(d.id)) return;
            var card = Instantiate(groundPrefab, d.position, Quaternion.identity, SceneContainers.GroundCards);
            card.Init(d.id, d.owner, d.value, cardSet, pop);
            visuals[d.id] = card;
            if (pop) AudioManager.Play("card_land", d.position, 0.5f);
        }

        private void DestroyVisual(uint id)
        {
            if (visuals.TryGetValue(id, out var v) && v != null)
            {
                AudioManager.Play("pickup", v.transform.position, 0.45f, 1f, 0.12f);
                Destroy(v.gameObject);
            }
            visuals.Remove(id);
        }
    }
}
