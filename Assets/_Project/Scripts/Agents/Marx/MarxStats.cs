using UnityEngine;

namespace Overpowered
{
    /// <summary>Marx's numbers for the stats panel (Tab) and his HUD panel, read live from his skills.</summary>
    public class MarxStats : MonoBehaviour, IStatsInfo, IHudInfo
    {
        private Health health;
        private PlayerController move;
        private SickleHammer weapon;
        private Revolution revolution;
        private CartRider rider;
        private TileLayer layer;

        private void Awake()
        {
            health = GetComponent<Health>();
            move = GetComponent<PlayerController>();
            weapon = GetComponent<SickleHammer>();
            revolution = GetComponent<Revolution>();
            rider = GetComponent<CartRider>();
            layer = GetComponent<TileLayer>();
        }

        public string StatsText =>
            "[#e05a4a]MARX[/]\n" +
            $"HEALTH {health.Max:0}   SPEED {move.BaseSpeed:0.0}\n" +
            "[#f2d95a]PASSIVE[/]  MOMENTUM\n" +
            $"  +{weapon.SpeedPerStack * 100f:0}% ATTACK SPEED PER HIT, UP TO {weapon.MaxStacks}   FADES {weapon.FadeDelay:0.#} S AFTER A HIT, ONE EVERY {weapon.FadePeriod:0.#} S\n" +
            "[#f2d95a]PRIMARY[/]  SICKLE AND HAMMER, IN TURN\n" +
            $"  EVERY {weapon.BaseCooldown:0.00} S, DOWN TO {weapon.FastestCooldown:0.00} S\n" +
            $"  SICKLE {weapon.SickleDamage:0} DAMAGE, A THRUST {weapon.SickleReach:0.0} LONG: DRAGS EVERYONE ON IT TO {weapon.PullTo:0.0} IN FRONT\n" +
            $"  HAMMER {weapon.HammerDamage:0} DAMAGE, REACH {weapon.HammerReach:0.0}, ARC {weapon.Arc:0}, KNOCKS {weapon.PushDistance:0.0} BACK\n" +
            "[#f2d95a]SECONDARY[/]  TILES (HOLD)\n" +
            $"  {layer.MaxCharges} CHARGES, ONE TILE EACH   ONE COMES BACK EVERY {layer.ChargeTime:0.#} S\n" +
            "  SICKLE NEXT: CROP FIELDS (A BUSH: HIDDEN FROM OUTSIDE)   HAMMER NEXT: TRACKS\n" +
            $"  STEP ON THE END OF A LINE TO RIDE, {(rider != null ? rider.Speed : 12f):0} UNITS/S   ANYONE CAN USE THEM\n" +
            "[#f2d95a]SPECIAL[/]  THE REVOLUTION\n" +
            $"  COOLDOWN {revolution.CooldownDuration:0} S   WARNING {revolution.Warning:0.0} S\n" +
            $"  TRACKS EXPLODE: {revolution.TrackDamage:0} TO ENEMIES WITHIN {revolution.TrackReach} CELL, ONCE EACH\n" +
            $"  FIELDS BURN {revolution.BurnSeconds:0} S: {revolution.BurnDamage:0} EVERY {revolution.BurnPeriod:0.0} S, NOT TO YOU\n" +
            $"  ENEMIES IN THE FIRE MOVE AT {revolution.BurnSlow * 100f:0}% SPEED";

        public string HudText
        {
            get
            {
                var world = TileWorld.Instance;
                ulong me = GetComponent<Unity.Netcode.NetworkObject>().OwnerClientId;
                int fields = world != null ? world.CountOwned(me, TileData.Field) : 0;
                int tracks = world != null ? world.CountOwned(me, TileData.Track) : 0;
                string next = weapon.HammerNext ? "HAMMER: TRACKS" : "SICKLE: FIELDS";
                string special = revolution.CooldownRemaining > 0f ? $"REVOLUTION IN {revolution.CooldownRemaining:0}" : "REVOLUTION READY";
                string tilesLeft = layer.Charges < layer.MaxCharges ? $"TILES {layer.Charges}/{layer.MaxCharges}  +1 IN {layer.NextChargeIn:0.0}" : $"TILES {layer.Charges}/{layer.MaxCharges}";
                return $"NEXT {next}\n{tilesLeft}\nMOMENTUM {weapon.Momentum}/{weapon.MaxStacks}\n{fields} FIELDS  {tracks} TRACKS\n{special}";
            }
        }
    }
}
