using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// Marx's Special (space): the revolution. His fields catch fire at once; his tracks flash a short warning, then every
    /// track explodes (each enemy near any track is hit once) and is gone, while every field burns for a while, hurting
    /// anyone standing in it except him, before it is gone too. Afterwards he builds again from nothing.
    /// Decided on the server; every machine shows it from the tile list (late joiners included).
    /// </summary>
    public class Revolution : NetworkBehaviour, ISkillCooldown, IResetCooldown, ISkillAvailable, IMatchReset
    {
        [SerializeField] private float cooldown = 15f;
        [SerializeField] private float warning = 0.6f;
        [Header("Track explosion")]
        [SerializeField] private float trackDamage = 40f;
        [Tooltip("In cells: an enemy this many cells or fewer from a track is hit.")]
        [SerializeField] private int trackReach = 1;
        [Header("Burning fields")]
        [SerializeField] private float burnSeconds = 5f;
        [SerializeField] private float burnDamage = 10f;
        [SerializeField] private float burnPeriod = 0.5f;
        [Tooltip("Enemies in a burning field move at this times their speed, so the fire holds them.")]
        [Range(0f, 1f)] [SerializeField] private float burnSlow = 0.6f;

        private Health health;
        private StatusEffects status;
        private float readyAt, serverReadyAt;
        private bool running;
        private readonly List<Vector2Int> cells = new List<Vector2Int>();
        private readonly HashSet<Vector2Int> cellSet = new HashSet<Vector2Int>();

        public float CooldownDuration => cooldown;
        public float CooldownRemaining => Mathf.Max(0f, readyAt - Time.time);
        /// <summary>Only with something built to blow up.</summary>
        public bool Available => TileWorld.Instance != null && TileWorld.Instance.CountOwned(OwnerClientId) > 0;
        public float Warning => warning;
        public float TrackDamage => trackDamage;
        public int TrackReach => trackReach;
        public float BurnSeconds => burnSeconds;
        public float BurnDamage => burnDamage;
        public float BurnPeriod => burnPeriod;
        public float BurnSlow => burnSlow;

        private void Awake()
        {
            health = GetComponent<Health>();
            status = GetComponent<StatusEffects>();
        }

        private bool CanAct => !health.IsDead && !MatchManager.Locked && (status == null || !status.NoAbilities);

        private void Update()
        {
            if (IsOwner && IsSpawned && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame
                && !InputGate.Blocked && Time.time >= readyAt && CanAct && Available)
            {
                readyAt = Time.time + cooldown;
                RevoltRpc();
            }
        }

        [Rpc(SendTo.Server)]
        private void RevoltRpc()
        {
            if (running || !CanAct || !Available || Time.time < serverReadyAt - 0.2f) return;
            serverReadyAt = Time.time + cooldown;
            StartCoroutine(Run());
        }

        // The fields catch fire at once; the tracks flash a warning first, then explode. Both run side by side.
        private IEnumerator Run()
        {
            running = true;
            var world = TileWorld.Instance;
            ulong me = OwnerClientId;
            world.SetStateOwned(me, TileData.Field, TileData.Normal, TileData.Burning);
            world.SetStateOwned(me, TileData.Track, TileData.Normal, TileData.Warning);
            // The warning sound is for the tracks only: with none down, the burning fields have their own sound
            world.Owned(me, TileData.Track, cells, TileData.Warning);
            if (cells.Count > 0) WarnedRpc();
            var fire = StartCoroutine(BurnFields(world, me));
            yield return ExplodeTracks(world, me);
            yield return fire;
            running = false;
        }

        private IEnumerator ExplodeTracks(TileWorld world, ulong me)
        {
            yield return new WaitForSeconds(warning);

            // Every warned track explodes: each enemy near any of them is hit once
            world.Owned(me, TileData.Track, cells, TileData.Warning);
            cellSet.Clear();
            foreach (var c in cells) cellSet.Add(c);
            if (cellSet.Count > 0)
            {
                foreach (var target in FindObjectsByType<Health>())
                {
                    if (target == health || target.IsDead || !target.IsSpawned) continue;
                    if (!NearTrack(target.transform.position, out Vector2 from)) continue;
                    Vector2 away = (Vector2)target.transform.position - from;
                    target.TakeDamage(trackDamage, away.sqrMagnitude > 0.0001f ? away.normalized : Vector2.up, me);
                }
            }
            world.SetStateOwned(me, TileData.Track, TileData.Warning, TileData.Exploding);

            // The blast shows for a moment, then the tracks are gone
            yield return new WaitForSeconds(0.35f);
            world.RemoveOwned(me, TileData.Track, TileData.Exploding);
        }

        // A tick every period while it burns (5 s at 0.5 s is 10 ticks), counted so a slow frame cannot add one
        private IEnumerator BurnFields(TileWorld world, ulong me)
        {
            int ticks = Mathf.Max(1, Mathf.RoundToInt(burnSeconds / burnPeriod));
            float nextTick = Time.time + burnPeriod;
            Burn(world, me, false); // the slow starts the moment it lights; the first damage comes a tick later
            for (int i = 0; i < ticks; i++)
            {
                yield return new WaitForSeconds(Mathf.Max(0.01f, nextTick - Time.time));
                nextTick += burnPeriod;
                Burn(world, me, true);
            }
            world.RemoveOwned(me, TileData.Field, TileData.Burning);
        }

        // Within reach of a track: the enemy's cell is at most `trackReach` cells from it in each direction
        private bool NearTrack(Vector2 p, out Vector2 from)
        {
            var c = TileWorld.CellOf(p);
            for (int dx = -trackReach; dx <= trackReach; dx++)
                for (int dy = -trackReach; dy <= trackReach; dy++)
                {
                    var t = new Vector2Int(c.x + dx, c.y + dy);
                    if (cellSet.Contains(t)) { from = TileWorld.CenterOf(t); return true; }
                }
            from = p;
            return false;
        }

        // Everyone standing in one of his burning fields takes a tick and is slowed (refreshed each tick), except him
        private void Burn(TileWorld world, ulong me, bool hurt)
        {
            foreach (var target in FindObjectsByType<Health>())
            {
                if (target == health || target.IsDead || !target.IsSpawned) continue;
                if (!world.TryGet(TileWorld.CellOf(target.transform.position), out var t)) continue;
                if (t.kind != TileData.Field || t.state != TileData.Burning || t.owner != me) continue;
                if (hurt) target.TakeDamage(burnDamage, Vector2.zero, me);
                var status = target.GetComponent<StatusEffects>();
                if (status != null) status.Slow(burnSlow, burnPeriod + 0.2f); // lingers a moment after stepping out
            }
        }

        [Rpc(SendTo.Everyone)]
        private void WarnedRpc()
        {
            AudioManager.Play("warning", transform.position, 0.9f);
            if (IsOwner && CameraRig.Instance != null) CameraRig.Instance.Shake(0.1f);
        }

        public void ResetForMatch()
        {
            StopAllCoroutines();
            running = false;
            serverReadyAt = 0f;
            ResetCooldownRpc();
        }

        [Rpc(SendTo.Owner)]
        private void ResetCooldownRpc() => readyAt = 0f;

        public override void OnNetworkDespawn() { StopAllCoroutines(); running = false; }

        public void ResetCooldown() { readyAt = 0f; serverReadyAt = 0f; }
    }
}
