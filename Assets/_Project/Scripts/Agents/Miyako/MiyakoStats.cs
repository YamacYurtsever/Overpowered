using UnityEngine;

namespace Overpowered
{
    /// <summary>Miyako's numbers for the stats panel, read live from her skills.</summary>
    public class MiyakoStats : MonoBehaviour, IStatsInfo
    {
        private Health health;
        private PlayerController move;
        private BubbleKit kit;
        private BubbleShooter shooter;
        private BubbleDash dash;
        private BubbleStorm storm;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            kit = GetComponent<BubbleKit>();
            shooter = GetComponent<BubbleShooter>();
            dash = GetComponent<BubbleDash>();
            storm = GetComponent<BubbleStorm>();
        }

        public string StatsText =>
            "[#4aa0f0]MIYAKO[/]\n" +
            $"HEALTH {health.Max:0}   SPEED {move.BaseSpeed:0.0}\n" +
            "[#f2d95a]PRIMARY[/]  BUBBLES\n" +
            $"  DAMAGE {kit.Damage:0}   RANGE {shooter.Range:0.0}   EVERY {shooter.CooldownDuration:0.00} S   LASTS {shooter.Life:0.#} S\n" +
            $"  SLOWS ENEMIES TO {kit.SlowFactor * 100f:0}% FOR {kit.SlowSeconds:0.#} S\n" +
            "[#f2d95a]SECONDARY[/]  BUBBLE DASH\n" +
            $"  SPEED {dash.Speed:0}   FLY DAMAGE {dash.ContactDamage:0}   POP DAMAGE {kit.BurstDamage:0} (RADIUS {kit.BurstRadius:0.#})\n" +
            $"  COOLDOWN {dash.CooldownDuration:0.#} S   UNTOUCHABLE WHILE DASHING\n" +
            "[#f2d95a]SPECIAL[/]  BUBBLE STORM\n" +
            $"  {storm.Count} BUBBLES   COOLDOWN {storm.CooldownDuration:0.#} S";
    }
}
