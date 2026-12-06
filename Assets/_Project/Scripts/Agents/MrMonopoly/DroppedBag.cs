using UnityEngine;

namespace Overpowered
{
    /// <summary>The empty bag lying where it landed. Walking over it takes it back. It blinks as its timer runs out.</summary>
    public class DroppedBag : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer sprite;

        private BagSpecial owner;
        private float availableAt;
        private float returnAt;

        public void Init(BagSpecial special, float returnTime)
        {
            owner = special;
            availableAt = Time.time + 0.4f;
            returnAt = Time.time + returnTime;
        }

        private void Update()
        {
            if (owner == null || owner.Bag.HasBag) { Destroy(gameObject); return; } // owner died and got a fresh bag

            float left = returnAt - Time.time;
            if (left < 1.5f) sprite.enabled = Mathf.Sin(Time.time * 24f) > -0.2f; // blink before it goes back
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            if (owner == null || !owner.IsServer || Time.time < availableAt) return; // the server decides pickups
            if (other.GetComponentInParent<BagSpecial>() == owner) owner.ReturnBag();
        }
    }
}
