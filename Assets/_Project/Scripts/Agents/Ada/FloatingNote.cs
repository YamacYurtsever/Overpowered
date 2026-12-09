using UnityEngine;

namespace Overpowered
{
    /// <summary>Every machine: a music note that floats up from Ada while she calls, swaying, and fades.</summary>
    public class FloatingNote : MonoBehaviour
    {
        private SpriteRenderer sr;
        private float t, sway;
        private Vector3 start;

        private void Start() { sr = GetComponent<SpriteRenderer>(); start = transform.position; sway = Random.value * 6f; }

        private void Update()
        {
            t += Time.deltaTime;
            transform.position = start + new Vector3(Mathf.Sin(t * 7f + sway) * 0.12f, t * 0.9f, 0f);
            var c = sr.color;
            c.a = 1f - t / 0.8f;
            sr.color = c;
            if (t >= 0.8f) Destroy(gameObject);
        }
    }
}
