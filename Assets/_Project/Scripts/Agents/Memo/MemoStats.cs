using UnityEngine;

namespace Overpowered
{
    /// <summary>Memo's numbers for the stats panel (Tab) and his HUD panel, read live from his skills.</summary>
    public class MemoStats : MonoBehaviour, IStatsInfo, IHudInfo
    {
        private Health health;
        private PlayerController move;
        private VerseKit kit;
        private VerseShooter shooter;
        private Vanish vanish;
        private MountainCaster caster;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            kit = GetComponent<VerseKit>();
            shooter = GetComponent<VerseShooter>();
            vanish = GetComponent<Vanish>();
            caster = GetComponent<MountainCaster>();
        }

        public string StatsText =>
            "[#f2e3a0]MEMO[/]\n" +
            $"HEALTH {health.Max:0}   SPEED {move.BaseSpeed:0.0}\n" +
            "[#f2d95a]PRIMARY[/]  VERSES\n" +
            $"  {shooter.Count} PER SHOT   DAMAGE {kit.Damage:0} EACH   RANGE {shooter.Range:0}   EVERY {shooter.CooldownDuration:0.0#} S\n" +
            $"  {kit.HitsForBeliever} HITS IN {kit.HitWindow:0} S: A BELIEVER CANNOT HURT YOU FOR {kit.BelieverSeconds:0} S\n" +
            "[#f2d95a]SECONDARY[/]  VANISH\n" +
            $"  INVISIBLE {vanish.Duration:0.#} S   COOLDOWN {vanish.CooldownDuration:0} S   ATTACKING OR A HIT ENDS IT\n" +
            "[#f2d95a]SPECIAL[/]  MOUNTAIN\n" +
            $"  RANGE {caster.Range:0}   DAMAGE {caster.BlastDamage:0} (RADIUS {caster.BlastRadius:0.#})   STANDS {caster.Life:0} S   COOLDOWN {caster.CooldownDuration:0} S\n" +
            $"  YOUR VERSES COME OUT THE OTHER SIDE DOUBLED, RANGE RESET";

        public string HudText =>
            vanish.Invisible ? "INVISIBLE" :
            vanish.CooldownRemaining > 0f ? $"VANISH IN {vanish.CooldownRemaining:0.0}" : "VANISH READY";
    }
}
