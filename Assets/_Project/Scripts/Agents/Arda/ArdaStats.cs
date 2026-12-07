using UnityEngine;

namespace Overpowered
{
    /// <summary>Arda's numbers for the stats panel (Tab) and his HUD panel, read live from his skills.</summary>
    public class ArdaStats : MonoBehaviour, IStatsInfo, IHudInfo
    {
        private Health health;
        private PlayerController move;
        private GolfSwing swing;
        private ScubaDive dive;
        private DriverClub driver;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            swing = GetComponent<GolfSwing>();
            dive = GetComponent<ScubaDive>();
            driver = GetComponent<DriverClub>();
        }

        public string StatsText =>
            "[#8fd0f5]ARDA[/]\n" +
            $"HEALTH {health.Max:0}   SPEED {move.BaseSpeed:0.0}\n" +
            "[#f2d95a]PRIMARY[/]  GOLF SWING\n" +
            $"  DAMAGE {swing.Damage:0}   ARC {swing.Arc:0}   REACH {swing.Reach:0.0}   EVERY {swing.CooldownDuration:0.00} S\n" +
            "[#f2d95a]SECONDARY[/]  SCUBA DIVE\n" +
            $"  UNTOUCHABLE UP TO {dive.MaxDuration:0.#} S   SWIMS AFTER THE CURSOR, THROUGH WALLS   CLICK AGAIN TO SURFACE\n" +
            $"  SPEED {dive.SwimSpeedStart * 100f:0}% RISING TO {dive.SwimSpeedEnd * 100f:0}%\n" +
            $"  COOLDOWN {dive.CooldownDuration:0} S FROM WHEN YOU COME UP   A KILL MAKES IT READY AGAIN\n" +
            $"  THE SHARK BITES FOR {dive.BiteDamage:0} (RADIUS {dive.BiteRadius:0.#})\n" +
            "[#f2d95a]SPECIAL[/]  THE DRIVER\n" +
            $"  {driver.Duration:0} S   COOLDOWN {driver.CooldownDuration:0} S   DAMAGE {swing.DriverDamage:0}   ARC {swing.DriverArc:0}   REACH {swing.DriverReach:0.0}\n" +
            "  KNOCKS PROJECTILES BACK: THEY KEEP THEIR DAMAGE AND HURT FOR YOU\n" +
            $"  HOLD CLICK TO SPIN: {swing.SpinDamage:0} DAMAGE ALL AROUND EVERY {swing.SpinPeriod:0.0} S";

        public string HudText =>
            dive.Diving ? $"UNDERWATER {dive.TimeLeft:0.0}\nRIGHT CLICK TO BITE" :
            driver.Active ? $"DRIVER {driver.TimeLeft:0.0}\nHOLD CLICK TO SPIN" :
            dive.CooldownRemaining > 0f ? $"DIVE IN {dive.CooldownRemaining:0.0}" : "DIVE READY";
    }
}
