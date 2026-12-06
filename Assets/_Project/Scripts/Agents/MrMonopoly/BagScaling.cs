using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// The more money in the bag, the bigger the bag looks and the slower Mr. Monopoly moves.
    /// Both follow the bag's money continuously and stop changing at <see cref="maxMoney"/>.
    /// </summary>
    [RequireComponent(typeof(Bag), typeof(PlayerController), typeof(PlayerAim))]
    public class BagScaling : MonoBehaviour
    {
        [Header("Reaches its extreme at this much money")]
        [SerializeField] private float maxMoney = 600f;

        [Header("Movement")]
        [Range(0.05f, 1f)] [SerializeField] private float minSpeedFactor = 0.25f;

        [Header("Bag size")]
        [SerializeField] private float emptyScale = 0.4f;
        [SerializeField] private float fullScale = 2.2f;
        [SerializeField] private float scaleSmoothing = 10f;
        [SerializeField] private float popAmount = 0.15f;
        [SerializeField] private float popDecay = 8f;

        private Bag bag;
        private PlayerController movement;
        private PlayerAim aim;
        private float shownScale;
        private float pop;
        private int lastMoney;

        /// <summary>0 for an empty bag up to 1 at maxMoney.</summary>
        public float Fullness => Mathf.Clamp01(bag.Money / maxMoney);

        private void Awake()
        {
            bag = GetComponent<Bag>();
            movement = GetComponent<PlayerController>();
            aim = GetComponent<PlayerAim>();
        }

        private void Start()
        {
            lastMoney = bag.Money;
            shownScale = TargetScale();
            Apply();
        }

        private void OnEnable() => GetComponent<Bag>().Changed += OnBagChanged;
        private void OnDisable() => GetComponent<Bag>().Changed -= OnBagChanged;

        private void OnBagChanged()
        {
            if (bag.Money > lastMoney) pop = popAmount; // a little bounce when it gets fuller
            lastMoney = bag.Money;
            movement.SpeedMultiplier = Mathf.Lerp(1f, minSpeedFactor, Fullness);
        }

        private float TargetScale() => Mathf.Lerp(emptyScale, fullScale, Fullness);

        private void Update()
        {
            shownScale = Mathf.Lerp(shownScale, TargetScale(), 1f - Mathf.Exp(-scaleSmoothing * Time.deltaTime));
            pop = Mathf.MoveTowards(pop, 0f, popDecay * popAmount * Time.deltaTime);
            Apply();
        }

        private void Apply()
        {
            movement.SpeedMultiplier = Mathf.Lerp(1f, minSpeedFactor, Fullness);
            aim.WeaponScale = shownScale * (1f + pop);
        }
    }
}
