using UnityEngine;

namespace Overpowered
{
    /// <summary>Ada's numbers for the stats panel (Tab) and her HUD panel, read live from her skills.</summary>
    public class AdaStats : MonoBehaviour, IStatsInfo, IHudInfo
    {
        private Health health;
        private PlayerController move;
        private AdaBalls balls;
        private AdaMount mount;
        private AdaPoodles poodles;
        private AdaLab lab;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            balls = GetComponent<AdaBalls>();
            mount = GetComponent<AdaMount>();
            poodles = GetComponent<AdaPoodles>();
            lab = GetComponent<AdaLab>();
        }

        public string StatsText =>
            "[#e8484a]ADA[/]\n" +
            $"HEALTH {health.BaseMax:0}   SPEED {move.BaseSpeed:0.0}\n" +
            "[#f2d95a]PASSIVE[/]  GOOD DOG\n" +
            $"  STAND STILL {mount.WaitSeconds:0.#} S AND YOUR LAB COMES: x{mount.SpeedFactor:0.0#} SPEED, IT TAKES THE NEXT HIT FOR YOU\n" +
            "[#f2d95a]PRIMARY[/]  TENNIS BALL\n" +
            $"  ROLLS TO THE CURSOR (UP TO {balls.Range:0}), +{balls.BounceBonus:0.#} RANGE PER WALL BOUNCE (UP TO {balls.MaxBounces})\n" +
            $"  EXPLODES {balls.Fuse:0.0#} S AFTER IT STOPS, OR AT ONCE ON TOUCH: {balls.Damage:0} DAMAGE, RADIUS {balls.BlastRadius:0.#}\n" +
            "[#f2d95a]SECONDARY[/]  POODLES (HOLD)\n" +
            $"  A POODLE EVERY {poodles.Interval:0.0#} S FOR UP TO {poodles.HoldTime:0.#} S (AT MOST {poodles.MaxPoodles}: M, A, R, S)   YOU TAKE {poodles.DamageTaken * 100f:0}% DAMAGE MEANWHILE\n" +
            $"  THEY BITE NEARBY ENEMIES AND CHASE YOUR LATEST BALL   COOLDOWN {poodles.Cooldown:0} S\n" +
            "[#f2d95a]SPECIAL[/]  BIG LAB\n" +
            $"  DROPS ON THE CURSOR: {lab.LandDamage:0} DAMAGE AND THROWS THEM UP. THEN FIGHTS FOR {lab.LabSeconds:0} S ({lab.LabHealth:0} HEALTH)\n" +
            $"  SPACE NEAR IT: GO INSIDE. BITE {lab.LickDamage:0}, LEAP {lab.LeapDamage:0} OVER {lab.LeapTime:0.0#} S   COOLDOWN {lab.CooldownDuration:0} S";

        public string HudText
        {
            get
            {
                string dog = mount.Mounted ? "RIDING YOUR LAB" : lab.Riding ? "" : mount.WaitLeft > 0f && mount.WaitLeft < mount.WaitSeconds ? $"LAB IN {mount.WaitLeft:0.0}" : "STAND STILL FOR YOUR LAB";
                string special = lab.Riding ? $"BIG LAB {lab.RidingLeft:0.0} S" : lab.LabOut ? "SPACE NEAR IT TO GO IN" : lab.CooldownRemaining > 0f ? $"BIG LAB IN {lab.CooldownRemaining:0.0}" : "BIG LAB READY";
                return (dog.Length > 0 ? dog + "\n" : "") + $"POODLES {poodles.Count}\n" + special;
            }
        }
    }
}
