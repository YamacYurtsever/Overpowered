using UnityEngine;

namespace Overpowered
{
    /// <summary>Smooth top-down follow with trauma-based screenshake.</summary>
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig Instance { get; private set; }

        [SerializeField] private Transform target;
        [SerializeField] private float smoothTime = 0.12f;
        [SerializeField] private float maxShakeOffset = 0.3f;
        [Tooltip("Shake from many sources (a recall hitting lots of cards) never adds up past this.")]
        [Range(0f, 1f)] [SerializeField] private float maxTrauma = 0.55f;
        [SerializeField] private float traumaDecay = 2.5f;

        private Vector3 velocity;
        private float trauma;

        private void Awake() => Instance = this;

        public void SetTarget(Transform t) => target = t;

        /// <summary>Adds shake. Trauma is squared for a punchy falloff and capped at maxTrauma.</summary>
        public void Shake(float amount) => trauma = Mathf.Min(maxTrauma, trauma + amount);

        private void LateUpdate()
        {
            Vector3 pos = transform.position;
            if (target != null)
            {
                Vector3 goal = new Vector3(target.position.x, target.position.y, pos.z);
                pos = Vector3.SmoothDamp(pos, goal, ref velocity, smoothTime);
            }

            if (trauma > 0f)
            {
                float s = trauma * trauma * maxShakeOffset;
                pos += new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * s;
                trauma = Mathf.Max(0f, trauma - traumaDecay * Time.deltaTime);
            }

            transform.position = pos;
        }
    }
}
