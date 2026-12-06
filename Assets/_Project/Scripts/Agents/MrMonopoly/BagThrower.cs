using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>Primary (left click): throws the next card in the bag queue.</summary>
    [RequireComponent(typeof(PlayerAim), typeof(Bag))]
    public class BagThrower : MonoBehaviour
    {
        [SerializeField] private ThrownCard thrownPrefab;
        [SerializeField] private GroundCard groundPrefab;
        [SerializeField] private CardSet cardSet;
        [SerializeField] private float cooldown = 0.3f;
        [SerializeField] private float throwSpeed = 12f;
        [SerializeField] private float range = 9f;
        [SerializeField] private float damagePerDollar = 2f;

        private PlayerAim aim;
        private Bag bag;
        private float nextThrow;

        private void Awake()
        {
            aim = GetComponent<PlayerAim>();
            bag = GetComponent<Bag>();
        }

        private void Update()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.isPressed || Time.time < nextThrow) return;
            if (!bag.TryTakeNext(out int value)) return;

            nextThrow = Time.time + cooldown;
            Vector2 dir = aim.AimDirection;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            var card = Instantiate(thrownPrefab, aim.WeaponPosition, Quaternion.Euler(0f, 0f, angle - 90f), SceneContainers.Projectiles); // art points up
            card.Launch(value, transform, groundPrefab, cardSet, dir * throwSpeed, range, damagePerDollar);
        }
    }
}
