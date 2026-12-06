using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// The more money in the bag, the bigger it looks and the slower Mr. Monopoly moves. There is no cap on either.
    ///
    /// Speed:  1 / (1 + (money / slowdownScale) ^ slowdownSharpness), so a heavy bag gets punishing but never reaches zero
    ///         (a small safety floor keeps him from freezing completely).
    /// Size:   emptyScale + sizeGrowth * sqrt(money), which grows forever but more slowly the bigger it gets.
    /// </summary>
    [RequireComponent(typeof(Bag), typeof(PlayerController), typeof(PlayerAim))]
    public class BagScaling : MonoBehaviour
    {
        [Header("Movement (money at which speed is halved, and how sharply it falls)")]
        [SerializeField] private float slowdownScale = 500f;
        [SerializeField] private float slowdownSharpness = 1.3f;
        [Range(0f, 0.2f)] [SerializeField] private float minSpeed = 0.03f;

        [Header("Bag size")]
        [SerializeField] private float emptyScale = 0.4f;
        [SerializeField] private float sizeGrowth = 0.0367f;
        [SerializeField] private float scaleSmoothing = 10f;
        [SerializeField] private float popAmount = 0.15f;
        [SerializeField] private float popDecay = 8f;

        private Bag bag;
        private PlayerController movement;
        private PlayerAim aim;
        private float shownScale;
        private float pop;
        private int lastMoney;

        public float SpeedFactor => Mathf.Max(minSpeed, 1f / (1f + Mathf.Pow(bag.Money / slowdownScale, slowdownSharpness)));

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
            movement.SpeedMultiplier = SpeedFactor;
        }

        private float TargetScale() => emptyScale + sizeGrowth * Mathf.Sqrt(bag.Money);

        private void Update()
        {
            shownScale = Mathf.Lerp(shownScale, TargetScale(), 1f - Mathf.Exp(-scaleSmoothing * Time.deltaTime));
            pop = Mathf.MoveTowards(pop, 0f, popDecay * popAmount * Time.deltaTime);
            Apply();
        }

        private void Apply()
        {
            movement.SpeedMultiplier = SpeedFactor;
            aim.WeaponScale = shownScale * (1f + pop);
        }
    }
}
