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
        private Fervor fervor;
        private MountainCaster caster;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            kit = GetComponent<VerseKit>();
            shooter = GetComponent<VerseShooter>();
            fervor = GetComponent<Fervor>();
            caster = GetComponent<MountainCaster>();
        }

        public string StatsText =>
            "[#f2e3a0]MEMO[/]\n" +
            $"HEALTH {health.Max:0}   SPEED {move.BaseSpeed:0.0}\n" +
            "[#f2d95a]PRIMARY[/]  VERSES\n" +
            $"  {shooter.Count} PER SHOT   DAMAGE {kit.Damage:0} EACH   RANGE {shooter.Range:0}   EVERY {shooter.CooldownDuration:0.0#} S\n" +
            $"  {kit.HitsForBeliever} HITS IN {kit.HitWindow:0} S: A BELIEVER CANNOT HURT YOU FOR {kit.BelieverSeconds:0} S\n" +
            "[#f2d95a]SECONDARY[/]  FERVOR\n" +
            $"  {fervor.Duration:0.#} S   EVERY {fervor.FireInterval:0.0#} S   DAMAGE x{fervor.DamageScale:0.#} (RED)   SPEED {fervor.SpeedFactor * 100f:0}%   COOLDOWN {fervor.CooldownDuration:0} S\n" +
            "[#f2d95a]SPECIAL[/]  MOUNTAIN\n" +
            $"  RANGE {caster.Range:0}   DAMAGE {caster.BlastDamage:0} (RADIUS {caster.BlastRadius:0.#})   STANDS {caster.Life:0} S   COOLDOWN {caster.CooldownDuration:0} S\n" +
            $"  YOUR VERSES COME OUT THE OTHER SIDE DOUBLED, RANGE RESET";

        public string HudText =>
            fervor.Active ? "FERVOR" :
            fervor.CooldownRemaining > 0f ? $"FERVOR IN {fervor.CooldownRemaining:0.0}" : "FERVOR READY";
    }
}
