using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>Top-down WASD movement. SpeedMultiplier is where the bag slowdown plugs in (M2.2).</summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerController : MonoBehaviour
    {
        [SerializeField] private float baseSpeed = 5f;
        [SerializeField] private float acceleration = 60f;
        [SerializeField] private Animator animator;

        public float SpeedMultiplier { get; set; } = 1f;
        public float BaseSpeed => baseSpeed;
        /// <summary>While true input is ignored and this does not touch the velocity (a skill is moving the player).</summary>
        public bool Frozen { get; set; }
        public Vector2 MoveInput { get; private set; }
        /// <summary>When set, a skill steers instead of WASD (Arda swimming toward the cursor).</summary>
        public Vector2? Steer { get; set; }

        private Rigidbody2D rb;
        private StatusEffects status;
        private static readonly int SpeedParam = Animator.StringToHash("speed");

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            status = GetComponent<StatusEffects>();
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null || Frozen || MatchManager.Locked || InputGate.MenuOpen || (status != null && status.IsStunned))
            {
                MoveInput = Vector2.zero;
                if (animator != null) animator.SetFloat(SpeedParam, 0f);
                return;
            }

            float x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            MoveInput = Steer ?? Vector2.ClampMagnitude(new Vector2(x, y), 1f);

            if (animator != null)
                animator.SetFloat(SpeedParam, MoveInput.sqrMagnitude);
        }

        private void FixedUpdate()
        {
            if (Frozen) return;
            Vector2 target = MoveInput * (baseSpeed * SpeedMultiplier * (status != null ? status.SpeedFactor : 1f));
            rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, target, acceleration * Time.fixedDeltaTime);
        }
    }
}
