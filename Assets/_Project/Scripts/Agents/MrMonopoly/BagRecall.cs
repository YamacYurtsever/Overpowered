using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Secondary (right click or E): every card on the ground flies back into the bag,
    /// damaging and stunning each enemy it passes through. (The walk-over pickup lives on GroundCard.)
    /// </summary>
    [RequireComponent(typeof(Bag))]
    public class BagRecall : MonoBehaviour, ISkillCooldown
    {
        [SerializeField] private float cooldown = 3f;
        [SerializeField] private float damagePerDollar = 0.5f;
        [SerializeField] private float stunDuration = 1f;
        [SerializeField] private float startSpeed = 10f;
        [SerializeField] private float maxSpeed = 28f;
        [SerializeField] private float acceleration = 40f;
        [SerializeField] private float shake = 0.2f;

        private float readyAt;
        private StatusEffects status;
        private Health health;

        public Bag Bag { get; private set; }
        public Vector2 Target => (Vector2)transform.position + new Vector2(0f, 0.1f);
        public float DamagePerDollar => damagePerDollar;
        public float StunDuration => stunDuration;
        public float StartSpeed => startSpeed;
        public float MaxSpeed => maxSpeed;
        public float Acceleration => acceleration;
        public bool OwnerDead => health != null && health.IsDead;
        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);

        private void Awake()
        {
            Bag = GetComponent<Bag>();
            status = GetComponent<StatusEffects>();
            health = GetComponent<Health>();
        }

        private void Update()
        {
            bool pressed = (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
                        || (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame);
            if (pressed) TryRecall();
        }

        public bool TryRecall()
        {
            if (Time.time < readyAt) return false;
            if (status != null && status.IsStunned) return false;
            if (GroundCard.All.Count == 0) return false;

            readyAt = Time.time + cooldown;
            foreach (var card in GroundCard.All.ToArray()) card.BeginRecall(this);
            if (CameraRig.Instance != null) CameraRig.Instance.Shake(shake);
            return true;
        }
    }
}
