using UnityEngine;

namespace Overpowered
{
    /// <summary>A bill from the Special's burst: flies out, spins, slows down and fades. Purely visual.</summary>
    public class FlyingBill : MonoBehaviour
    {
        private SpriteRenderer sr;
        private Vector2 velocity;
        private float spin;
        private float life;
        private float age;

        public static void Spawn(Sprite sprite, Vector2 position, Vector2 velocity, float lifetime)
        {
            var go = new GameObject("Bill", typeof(SpriteRenderer));
            go.transform.SetParent(SceneContainers.Fx, false);
            go.transform.position = position;
            go.transform.localScale = Vector3.one * 1.5f;
            go.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 14;
            var fb = go.AddComponent<FlyingBill>();
            fb.sr = sr;
            fb.velocity = velocity;
            fb.spin = Random.Range(-720f, 720f);
            fb.life = lifetime;
        }

        private void Update()
        {
            age += Time.deltaTime;
            velocity *= Mathf.Exp(-3f * Time.deltaTime);
            transform.position += (Vector3)(velocity * Time.deltaTime);
            transform.Rotate(0f, 0f, spin * Time.deltaTime);
            float k = Mathf.Clamp01(age / life);
            var c = sr.color; c.a = 1f - k * k; sr.color = c;
            if (age >= life) Destroy(gameObject);
        }
    }
}
