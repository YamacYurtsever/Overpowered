using UnityEngine;

namespace Overpowered
{
    /// <summary>Pulses a sprite yellow while its owner is stunned.</summary>
    [RequireComponent(typeof(StatusEffects))]
    public class StunVisual : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer target;
        [SerializeField] private Color stunColor = new Color(1f, 0.95f, 0.3f);

        private StatusEffects status;
        private Color baseColor = Color.white;
        private bool showing;

        private void Awake()
        {
            status = GetComponent<StatusEffects>();
            if (target != null) baseColor = target.color;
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
            else if (showing)
            {
                showing = false;
                target.color = baseColor;
            }
        }
    }
}
