using UnityEngine;

namespace Overpowered
{
    /// <summary>Pulses a sprite yellow while its owner is stunned.</summary>
    [RequireComponent(typeof(StatusEffects))]
    public class StunVisual : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer target;
        [SerializeField] private Color stunColor = new Color(1f, 0.95f, 0.3f);

        [SerializeField] private Color slowColor = new Color(0.45f, 0.8f, 1f);

        private StatusEffects status;
        private Color baseColor = Color.white;
        private bool showing;
        private float hopStart = -10f, hopTime;
        private Vector3 hopBase;
        private bool hopping;
        private SpriteRenderer hopShadow;

        private void Awake()
        {
            status = GetComponent<StatusEffects>();
            if (target != null) baseColor = target.color;
            status.Launched += OnLaunched;
        }

        private void OnDestroy() { if (status != null) status.Launched -= OnLaunched; }

        private void OnLaunched(float seconds)
        {
            if (target == null) return;
            if (!hopping) hopBase = target.transform.localPosition;
            hopStart = Time.time;
            hopTime = seconds;
            hopping = true;
        }

        // Up in the air and back down: a hop of the sprite (the body itself stays where it is)
        private void LateUpdate()
        {
            if (!hopping || target == null) return;
            float t = (Time.time - hopStart) / Mathf.Max(0.01f, hopTime);
            if (t >= 1f)
            {
                target.transform.localPosition = hopBase;
                target.transform.localRotation = Quaternion.identity;
                hopping = false;
                if (hopShadow != null) hopShadow.enabled = false;
                return;
            }
            float h = Mathf.Sin(t * Mathf.PI);
            target.transform.localPosition = hopBase + Vector3.up * (h * 1.7f);
            // tumbling in the air: a wobble that settles as they come down
            target.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 3f) * 25f * (1f - t));

            // their shadow stays on the ground, smaller and lighter the higher they are
            if (hopShadow == null)
            {
                var go = new GameObject("Hop Shadow", typeof(SpriteRenderer));
                go.transform.SetParent(target.transform.parent, false);
                hopShadow = go.GetComponent<SpriteRenderer>();
                hopShadow.sortingLayerID = target.sortingLayerID;
                hopShadow.sortingOrder = target.sortingOrder - 2;
            }
            hopShadow.enabled = true;
            hopShadow.sprite = target.sprite;
            hopShadow.color = new Color(0f, 0f, 0f, 0.35f * (1f - 0.5f * h));
            hopShadow.transform.localPosition = hopBase + Vector3.down * 0.35f;
            hopShadow.transform.localScale = new Vector3(1f - 0.3f * h, 0.3f * (1f - 0.3f * h), 1f);
        }

        private void Update()
        {
            if (target == null) return;
            if (status.IsStunned)
            {
                showing = true;
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 22f);
                target.color = Color.Lerp(baseColor, stunColor, 0.35f + 0.5f * pulse);
            }
            else if (status.IsSlowed)
            {
                showing = true;
                target.color = Color.Lerp(baseColor, slowColor, 0.55f);
            }
            else if (showing)
            {
                showing = false;
                target.color = baseColor;
            }
        }
    }
}
