using UnityEngine;

namespace Overpowered
{
    /// <summary>Mr. Monopoly's numbers for the stats panel, read live from his skills.</summary>
    public class MonopolyStats : MonoBehaviour, IStatsInfo
    {
        private Health health;
        private PlayerController move;
        private BagThrower thrower;
        private BagRecall recall;
        private BagSpecial special;
        private Bag bag;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            thrower = GetComponent<BagThrower>();
            recall = GetComponent<BagRecall>();
            special = GetComponent<BagSpecial>();
            bag = GetComponent<Bag>();
        }

        public string StatsText
        {
            get
            {
                int money = Mathf.Max(bag.Money, 1);
                return
                    "[#73d173]MR. MONOPOLY[/]\n" +
                    $"HEALTH {health.Max:0}   SPEED {move.BaseSpeed:0.0} (SLOWED BY THE BAG)\n" +
                    "[#f2d95a]PRIMARY[/]  THROW A CARD\n" +
                    $"  DAMAGE {thrower.DamagePerDollar:0.#} PER $1   RANGE {thrower.Range:0}   EVERY {thrower.CooldownDuration:0.00} S\n" +
                    "[#f2d95a]SECONDARY[/]  RECALL\n" +
                    $"  DAMAGE {recall.DamagePerDollar:0.#} PER $1   STUN {recall.StunDuration:0.#} S   COOLDOWN {recall.CooldownDuration:0.#} S\n" +
                    "[#f2d95a]SPECIAL[/]  MONEY BOMB\n" +
                    $"  RANGE UP TO {special.MaxRange:0}   BAG BACK AFTER {special.CooldownDuration:0} S WITH ITS BEST {bag.StartCount} CARDS\n" +
                    $"  WITH YOUR ${money}: RADIUS {special.RadiusFor(money):0.0}  DAMAGE {special.DamageFor(money):0}";
            }
        }
    }
}
