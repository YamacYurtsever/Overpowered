using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Mr. Monopoly's bag, a queue of cards: throws take from the front, pickups go to the back.
    /// The starting order is fixed, ascending by value. Unbounded for now.
    /// </summary>
    public class Bag : MonoBehaviour
    {
        [SerializeField] private int startPerValue = 2;

        private readonly Queue<int> cards = new Queue<int>();
        private Health health;

        public int Count => cards.Count;
        public int Money { get; private set; }
        /// <summary>Value of the card the next throw will use, or 0 when the bag is empty.</summary>
        public int NextValue => cards.Count > 0 ? cards.Peek() : 0;
        public event Action Changed;

        private void Awake()
        {
            health = GetComponent<Health>();
            ResetToStart();
        }

        private void OnEnable() { if (health != null) health.Revived += ResetToStart; }
        private void OnDisable() { if (health != null) health.Revived -= ResetToStart; }

        public void ResetToStart()
        {
            var start = new List<int>();
            foreach (int v in CardValues.All)
                for (int i = 0; i < startPerValue; i++) start.Add(v);

            cards.Clear();
            Money = 0;
            foreach (int v in start) { cards.Enqueue(v); Money += v; }
            Changed?.Invoke();
        }

        /// <summary>Puts a card at the back of the queue.</summary>
        public void Add(int value)
        {
            cards.Enqueue(value);
            Money += value;
            Changed?.Invoke();
        }

        /// <summary>Takes the card at the front of the queue.</summary>
        public bool TryTakeNext(out int value)
        {
            value = 0;
            if (cards.Count == 0) return false;
            value = cards.Dequeue();
            Money -= value;
            Changed?.Invoke();
            return true;
        }
    }
}
