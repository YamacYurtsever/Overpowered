using UnityEngine;

namespace Overpowered
{
    /// <summary>Every machine: the big labrador's shadow growing where it will land, and the dog falling onto it.</summary>
    public class LabDropMarker : MonoBehaviour
    {
        private SpriteRenderer shadow, dog;
        private float radius, seconds, t;

        public void Begin(Sprite circle, Sprite labSprite, float radius, float dogScale, float seconds)
        {
            this.radius = radius;
            this.seconds = Mathf.Max(0.05f, seconds);
            shadow = Part("Shadow", circle, new Color(0f, 0f, 0f, 0.35f), 3);
            dog = Part("Falling Lab", labSprite, Color.white, 20);
            dog.transform.localScale = Vector3.one * dogScale;
        }

        private SpriteRenderer Part(string name, Sprite sprite, Color color, int order)
        {
            var go = new GameObject(name, typeof(SpriteRenderer));
            go.transform.SetParent(transform, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = order;
            return sr;
        }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / seconds);
            shadow.transform.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, k) * radius * 2f;
            dog.transform.localPosition = Vector3.up * Mathf.Lerp(7f, 0f, k * k); // falls faster and faster
            if (t >= seconds) Destroy(gameObject);
        }
    }
}
