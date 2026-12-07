using UnityEngine;

namespace Overpowered
{
    /// <summary>McGregor's numbers for the stats panel (Tab) and his HUD panel, read live from his skills.</summary>
    public class McGregorStats : MonoBehaviour, IStatsInfo, IHudInfo
    {
        private Health health;
        private PlayerController move;
        private Punches punches;
        private DollyThrow dolly;
        private Tattoos tattoos;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            punches = GetComponent<Punches>();
            dolly = GetComponent<DollyThrow>();
            tattoos = GetComponent<Tattoos>();
        }

        public string StatsText =>
            "[#5fb37c]MCGREGOR[/]\n" +
            $"HEALTH {health.Max:0}   SPEED {move.BaseSpeed:0.0}\n" +
            "[#f2d95a]PRIMARY[/]  PUNCHES\n" +
            $"  JAB, JAB, CROSS: {punches.JabDamage:0}, {punches.JabDamage:0}, {punches.CrossDamage:0} (THE CROSS KNOCKS BACK)   REACH {punches.Reach:0.0}   EVERY {punches.CooldownDuration:0.00} S\n" +
            $"  AFTER {punches.HitsForGloves} PUNCHES THAT HIT HE PUTS ON GLOVES: x{punches.GloveDamage:0.0} DAMAGE\n" +
            $"  {punches.GloveTimeout:0} S WITHOUT A HIT AND THEY COME OFF (THE COUNT STARTS OVER TOO)\n" +
            "[#f2d95a]SECONDARY[/]  THE DOLLY\n" +
            $"  THROWN OVER WALLS UP TO {dolly.Range:0}   {dolly.Damage:0} DAMAGE IN RADIUS {dolly.Radius:0.0} WHERE IT LANDS\n" +
            $"  THE WRECKAGE STAYS {dolly.WreckSeconds:0} S: RIGHT CLICK TO CHANGE PLACES WITH IT (AGAIN EVERY {dolly.SwapCooldown:0.0} S)\n" +
            "[#f2d95a]SPECIAL[/]  THE TATTOOS\n" +
            $"  THE TIGER FOR {tattoos.TigerSeconds:0} S: x{tattoos.TigerSpeed:0.00} SPEED, CLAWS {punches.TigerSwipe:0}, {punches.TigerSwipe:0}, {punches.TigerBigSwipe:0} (5 HITS: SILVER CLAWS)\n" +
            $"  RIGHT CLICK POUNCES UP TO {tattoos.PounceRange:0}: {tattoos.PounceDamage:0} DAMAGE ALL AROUND WHERE IT LANDS (RADIUS {tattoos.PounceRadius:0.0})\n" +
            "  A KILL AS THE TIGER (DUMMIES TOO) UNLOCKS THE GORILLA: PRESS SPECIAL BEFORE THE TIGER RUNS OUT\n" +
            $"  THE GORILLA FOR {tattoos.GorillaSeconds:0} S: BIGGER, x{tattoos.GorillaSpeed:0.00} SPEED, TAKES x{tattoos.GorillaDamageTaken:0.0} DAMAGE, PUNCHES {punches.GorillaJab:0}, {punches.GorillaJab:0}, THEN A GROUND SLAM {punches.GorillaCross:0} THAT THROWS EVERYONE AROUND IT UP (5 HITS: GOLD FISTS)\n" +
            "  EACH KILL AS THE GORILLA STARTS HIS TIME OVER\n" +
            $"  RIGHT CLICK LEAPS UP TO {tattoos.LeapRange:0}: {tattoos.LeapDamage:0} DAMAGE AND EVERYONE IN RADIUS {tattoos.LeapRadius:0.0} IS THROWN UP FOR {tattoos.LaunchSeconds:0.0} S\n" +
            $"  COOLDOWN {tattoos.SpecialCooldown:0} S FROM WHEN HE IS MCGREGOR AGAIN";

        public string HudText =>
            (tattoos.InForm ? (tattoos.Form == Tattoos.Tiger ? "TIGER " : "GORILLA ") + $"{tattoos.FormTimeLeft:0.0}" + (tattoos.Banked ? "  GORILLA READY" : "") + "\n"
                : "") +
            (punches.Gloved ? $"{punches.PassiveName} ON {punches.GloveTimeLeft:0.0}" : $"{punches.PassiveName} {punches.Hits}/{punches.HitsForGloves}") + "\n" +
            (tattoos.InForm ? (tattoos.LeapRemaining > 0f ? $"LEAP IN {tattoos.LeapRemaining:0.0}" : "LEAP READY") : dolly.HasWreck ? $"SWAP {dolly.WreckTimeLeft:0.0}" : dolly.CooldownRemaining > 0f ? $"DOLLY IN {dolly.CooldownRemaining:0.0}" : "DOLLY READY");
    }
}
