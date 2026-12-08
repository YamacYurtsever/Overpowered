using UnityEngine;

namespace Overpowered
{
    /// <summary>Gölge's numbers for the stats panel (Tab) and his HUD panel, read live from his skills.</summary>
    public class GolgeStats : MonoBehaviour, IStatsInfo, IHudInfo
    {
        private Health health;
        private PlayerController move;
        private GolgeBurn burn;
        private Fireballs fireballs;
        private FireZone zone;
        private Split split;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            burn = GetComponent<GolgeBurn>();
            fireballs = GetComponent<Fireballs>();
            zone = GetComponent<FireZone>();
            split = GetComponent<Split>();
        }

        public string StatsText =>
            "[#b98cff]GOLGE[/]\n" +
            $"HEALTH {health.BaseMax:0}   SPEED {move.BaseSpeed:0.0}\n" +
            "[#f2d95a]PASSIVE[/]  BURN\n" +
            $"  YOUR HITS SET ENEMIES ON FIRE: {burn.TickDamage:0.#} DAMAGE EVERY {burn.TickInterval:0.0#} S FOR {burn.Duration:0.#} S (A NEW HIT STARTS IT OVER)\n" +
            "[#f2d95a]PRIMARY[/]  FIREBALL\n" +
            $"  DAMAGE {fireballs.Damage:0}   RANGE {fireballs.Range:0}   EVERY {fireballs.CooldownDuration:0.0#} S\n" +
            $"  ON A BURNING ENEMY: +{fireballs.BurningBonus:0} DAMAGE AND SLOWED TO {fireballs.SlowFactor * 100f:0}% FOR {fireballs.SlowSeconds:0.#} S\n" +
            "[#f2d95a]SECONDARY[/]  FIRE ZONE\n" +
            $"  RANGE {zone.CastRange:0}   RADIUS {zone.Radius:0.#}   BLASTS AFTER {zone.ChargeTime:0.0#} S   DAMAGE {zone.Damage:0}   COOLDOWN {zone.CooldownDuration:0} S\n" +
            $"  BURNING ENEMIES ARE STUNNED FOR {zone.StunSeconds:0.#} S\n" +
            "[#f2d95a]SPECIAL[/]  SPLIT\n" +
            "  TWO OF YOU, EACH WITH HALF YOUR HEALTH AND ITS OWN COOLDOWNS. PRESS AGAIN TO SWITCH\n" +
            $"  WHEN ONE DIES YOU GO ON AS THE OTHER (FULL MAX HEALTH BACK)   COOLDOWN {split.CooldownDuration:0} S";

        public string HudText =>
            split.IsSplit ? "SPLIT\nSPACE TO SWITCH" :
            split.CooldownRemaining > 0f ? $"SPLIT IN {split.CooldownRemaining:0.0}" : "SPLIT READY";
    }
}
