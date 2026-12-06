using UnityEngine;

namespace Overpowered
{
    /// <summary>The whole bag, lobbed to a spot. It flies over everything and explodes when it lands.</summary>
    public class ThrownBag : MonoBehaviour
    {
        [SerializeField] private Transform visual;
        [SerializeField] private float arcHeight = 1.4f;

        private BagSpecial owner;
        private int money;
        private Vector2 start, target;
        private float duration, t;

        public void Launch(BagSpecial special, int moneyInBag, Vector2 from, Vector2 to, float speed, float visualScale)
        {
            owner = special;
            money = moneyInBag;
            start = from;
            target = to;
            duration = Mathf.Max(0.15f, Vector2.Distance(from, to) / speed);
            visual.localScale = Vector3.one * visualScale;
            transform.position = from;
        }

        private void Update()
        {
            t += Time.deltaTime / duration;
            float k = Mathf.Clamp01(t);
            transform.position = Vector2.Lerp(start, target, k);
            visual.localPosition = new Vector3(0f, 4f * arcHeight * k * (1f - k), 0f);
            visual.Rotate(0f, 0f, -540f * Time.deltaTime);

            if (t >= 1f)
            {
                if (owner.IsServer) owner.BagLanded(target, money); // only the server decides the blast
                Destroy(gameObject);
            }
        }
    }
}
