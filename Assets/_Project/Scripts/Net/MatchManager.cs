using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    public enum MatchState : byte { Lobby, Countdown, Playing, Ended }

    /// <summary>
    /// The match loop, run by the server: Lobby, countdown, fight, winner, and back again.
    /// Last player alive wins. A match needs 2+ players to end; with one player it is just practice.
    /// In the lobby you can fight and respawn freely.
    /// </summary>
    public class MatchManager : NetworkBehaviour
    {
        public static MatchManager Instance { get; private set; }
        public const int MinPlayers = 2;

        [SerializeField] private float countdownSeconds = 3f;

        private readonly NetworkVariable<byte> state = new NetworkVariable<byte>((byte)MatchState.Lobby);
        private readonly NetworkVariable<double> stateEndsAt = new NetworkVariable<double>(0);
        private readonly NetworkVariable<int> alive = new NetworkVariable<int>(0);
        private readonly NetworkVariable<ulong> winner = new NetworkVariable<ulong>(Health.NoAttacker);

        // The host decides whether the color outlines show, for everyone
        private readonly NetworkVariable<bool> outlines = new NetworkVariable<bool>(true);
        public bool OutlinesOn => outlines.Value;

        public void SetOutlines(bool on) { if (IsServer) outlines.Value = on; }

        public override void OnNetworkSpawn()
        {
            outlines.OnValueChanged += (a, b) => OutlineSettings.Notify();
            if (IsServer) outlines.Value = OutlineSettings.LocalPreference;
            OutlineSettings.Notify();
        }

        private readonly HashSet<NetPlayer> roundPlayers = new HashSet<NetPlayer>();
        private int startedCount;

        public MatchState State => (MatchState)state.Value;
        public int Alive => alive.Value;
        public int PlayerCount => NetPlayer.All.Count;
        public ulong Winner => winner.Value;
        public float CountdownLeft => Mathf.Max(0f, (float)(stateEndsAt.Value - NetworkManager.ServerTime.Time));

        /// <summary>Raised on every machine when a player is eliminated: victim id, attacker id (or none).</summary>
        public static event Action<ulong, ulong> Eliminated;

        /// <summary>True while players must not act: during the countdown and after the match ends.</summary>
        public static bool Locked =>
            Instance != null && Instance.IsSpawned && (Instance.State == MatchState.Countdown || Instance.State == MatchState.Ended);

        /// <summary>The name in the player's own color, using the pixel font's inline color tags.</summary>
        public static string ColoredName(ulong clientId) => "[#" + PlayerColors.Hex(NetPlayer.ColorOf(clientId)) + "]" + NameOf(clientId) + "[/]";

        public static string NameOf(ulong clientId)
        {
            foreach (var p in NetPlayer.All)
                if (p.OwnerClientId == clientId) return p.Name;
            return "PLAYER " + (clientId + 1);
        }

        private void Awake() => Instance = this;

        /// <summary>Server: start (or restart) a match.</summary>
        public void StartMatch()
        {
            if (!IsServer || (State != MatchState.Lobby && State != MatchState.Ended) || NetPlayer.All.Count < MinPlayers) return;

            if (CardWorld.Instance != null) CardWorld.Instance.Clear();
            if (TileWorld.Instance != null) TileWorld.Instance.Clear();
            if (BreakableWalls.Instance != null) BreakableWalls.Instance.Clear(); // broken walls stand again
            if (ZamzamWells.Instance != null) ZamzamWells.Instance.ResetAll(); // every well is ready
            RemoveDummies();
            foreach (var p in NetPlayer.All)
            {
                p.SetJoinedLate(false);
                p.GetComponent<Health>().ResetHealth();
                foreach (var r in p.GetComponents<IMatchReset>()) r.ResetForMatch();
                p.RespawnAtSpawnPoint();
            }
            ResetCooldownsRpc();
            winner.Value = Health.NoAttacker;
            stateEndsAt.Value = NetworkManager.ServerTime.Time + countdownSeconds;
            state.Value = (byte)MatchState.Countdown;
        }

        // Every skill is ready when a match starts, on every machine (the owner's timer drives the skill bar and input)
        [Rpc(SendTo.Everyone)]
        private void ResetCooldownsRpc()
        {
            foreach (var p in NetPlayer.All)
                foreach (var r in p.GetComponents<IResetCooldown>()) r.ResetCooldown();
        }

        // The training dummies are for the lobby only; a real match is players only
        private void RemoveDummies()
        {
            foreach (var h in FindObjectsByType<Health>(FindObjectsSortMode.None))
            {
                if (h.GetComponent<NetPlayer>() != null || h.GetComponent<GolgeShade>() != null || h.GetComponent<AdaDog>() != null) continue; // Gölge's other half and Ada's dogs go with their own resets
                var no = h.GetComponent<NetworkObject>();
                if (no != null && no.IsSpawned) no.Despawn(false);
            }
            HideDummiesRpc();
        }

        // Scene objects are hidden rather than destroyed, on every machine
        [Rpc(SendTo.Everyone)]
        private void HideDummiesRpc()
        {
            foreach (var h in FindObjectsByType<Health>(FindObjectsSortMode.None))
                if (h.GetComponent<NetPlayer>() == null && h.GetComponent<GolgeShade>() == null && h.GetComponent<AdaDog>() == null) h.gameObject.SetActive(false);
        }

        /// <summary>Server: a player died (called by NetPlayer).</summary>
        public void PlayerDied(NetPlayer victim)
        {
            if (!IsServer) return;
            ulong by = victim.GetComponent<Health>().LastAttacker;
            EliminatedRpc(victim.OwnerClientId, by == victim.OwnerClientId ? Health.NoAttacker : by);
        }

        [Rpc(SendTo.Everyone)]
        private void EliminatedRpc(ulong victim, ulong attacker) => Eliminated?.Invoke(victim, attacker);

        private void Update()
        {
            if (!IsServer) return;

            int count = 0;
            NetPlayer last = null;
            foreach (var p in NetPlayer.All)
                if (!p.GetComponent<Health>().IsDead) { count++; last = p; }
            if (alive.Value != count) alive.Value = count;

            if (State == MatchState.Countdown && NetworkManager.ServerTime.Time >= stateEndsAt.Value)
            {
                roundPlayers.Clear();
                foreach (var p in NetPlayer.All) roundPlayers.Add(p);
                startedCount = roundPlayers.Count;
                state.Value = (byte)MatchState.Playing;
            }
            else if (State == MatchState.Playing)
            {
                // Someone who joined mid-match watches from the sidelines
                foreach (var p in NetPlayer.All)
                    if (roundPlayers.Add(p)) { p.SetJoinedLate(true); p.GetComponent<Health>().TakeDamage(1e9f, Vector2.zero); }

                if (startedCount >= 2 && count <= 1)
                {
                    winner.Value = last != null ? last.OwnerClientId : Health.NoAttacker;
                    state.Value = (byte)MatchState.Ended;
                }
            }
        }
    }
}
