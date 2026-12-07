using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Online play through Unity's player-hosted sessions: a lobby list everyone can see, hosting one (with an optional
    /// password), and joining one. The host's own game is the server, as before; every player, host included, connects
    /// through Unity Relay, so nobody needs an IP address or an open port, and browsers (WebSockets) and the desktop
    /// apps (DTLS) can play together. Each copy of the game signs in anonymously under its own random profile, so two
    /// copies on one computer (or two browser tabs) count as two players. Direct IP (-host, -join) stays for LAN tests.
    /// </summary>
    public static class OnlineLobby
    {
        public const int MaxPlayers = 8;
        /// <summary>The shortest password the lobby service accepts.</summary>
        public const int MinPassword = 8;

        private const string KeyHost = "host", KeyMatch = "match", KeyVersion = "ver";

        /// <summary>One lobby in the list.</summary>
        public struct Entry
        {
            public string Id, Name, Host;
            public int Players, Max;
            public bool Locked, MatchOn, OtherVersion;
            /// <summary>A LAN game (LanDiscovery): joined straight at Address and Port, not through the services.</summary>
            public bool Lan;
            public string Address;
            public ushort Port;
            public bool Full => Players >= Max;
        }

        /// <summary>The lobby this machine is in, or null.</summary>
        public static ISession Current { get; private set; }
        public static bool InLobby => Current != null;
        public static bool IsHost => Current != null && Current.IsHost;

        private static Task signIn;
        private static bool matchOnSent;

        /// <summary>The lobby ended under this player (the host closed it, or this player was removed).</summary>
        public static event Action Ended;

        // Host only: which game connection belongs to which lobby player (sent in each player's connection data)
        private static readonly Dictionary<string, ulong> clientOf = new Dictionary<string, ulong>();
        private static readonly Dictionary<ulong, string> playerOf = new Dictionary<ulong, string>();

        /// <summary>This player's id with the services, or "" when not signed in (direct IP).</summary>
        public static string PlayerId =>
            UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn
                ? AuthenticationService.Instance.PlayerId : "";

        // The Editor enters Play mode without reloading scripts, so static fields would carry a finished sign-in and an
        // old lobby into the next Play session (the services reset their own state, and then would not start again)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            signIn = null;
            Current = null;
            matchOnSent = false;
            Ended = null;
            clientOf.Clear();
            playerOf.Clear();
        }

        /// <summary>Starts the services and signs in (once; again after a failure).</summary>
        public static Task SignIn() => signIn ??= DoSignIn();

        private static async Task DoSignIn()
        {
            try
            {
                if (UnityServices.State == ServicesInitializationState.Uninitialized)
                {
                    // A fresh profile per launch: copies of the game on one machine share saved data, and the lobby
                    // service refuses one player joining their own lobby twice
                    string profile = "p" + Guid.NewGuid().ToString("N").Substring(0, 12);
                    await UnityServices.InitializeAsync(new InitializationOptions().SetProfile(profile));
                }
                while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Yield();
                if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
            catch
            {
                signIn = null; // try again next time
                throw;
            }
        }

        /// <summary>Every open lobby, newest first.</summary>
        public static async Task<List<Entry>> List()
        {
            await SignIn();
            var result = await MultiplayerService.Instance.QuerySessionsAsync(new QuerySessionsOptions
            {
                Count = 50,
                SortOptions = new List<SortOption> { new SortOption(SortOrder.Descending, SortField.CreationTime) },
            });
            var list = new List<Entry>();
            foreach (var s in result.Sessions)
            {
                var props = s.Properties;
                string Prop(string key) => props != null && props.TryGetValue(key, out var p) && p != null ? p.Value : null;
                list.Add(new Entry
                {
                    Id = s.Id,
                    Name = string.IsNullOrEmpty(s.Name) ? "LOBBY" : s.Name,
                    Host = Prop(KeyHost) ?? "",
                    Max = s.MaxPlayers,
                    Players = s.MaxPlayers - s.AvailableSlots,
                    Locked = s.HasPassword,
                    MatchOn = Prop(KeyMatch) == "1",
                    OtherVersion = Prop(KeyVersion) != Application.version,
                });
            }
            return list;
        }

        /// <summary>Makes a lobby and starts hosting it. An empty password means anyone can join.</summary>
        public static async Task Host(string lobbyName, string password)
        {
            await SignIn();
            var options = new SessionOptions
            {
                Name = lobbyName,
                MaxPlayers = MaxPlayers,
                Password = string.IsNullOrEmpty(password) ? null : password,
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { KeyHost, new SessionProperty(NetBootstrap.LocalName) },
                    { KeyMatch, new SessionProperty("0") },
                    { KeyVersion, new SessionProperty(Application.version) },
                },
            }.WithRelayNetwork().WithNetworkHandler(new RelayNetworkHandler()); // starts the NetworkManager as host through Relay
            matchOnSent = false;
            Current = await MultiplayerService.Instance.CreateSessionAsync(options);
            Watch(Current);
        }

        /// <summary>A private lobby for one: playing alone in a browser (it cannot host without Relay). Not listed.</summary>
        public static async Task HostSolo()
        {
            await SignIn();
            var options = new SessionOptions
            {
                Name = "SOLO",
                MaxPlayers = 1,
                IsPrivate = true,
            }.WithRelayNetwork().WithNetworkHandler(new RelayNetworkHandler());
            matchOnSent = false;
            Current = await MultiplayerService.Instance.CreateSessionAsync(options);
            Watch(Current);
        }

        /// <summary>Joins a lobby from the list and connects to its host.</summary>
        public static async Task Join(string id, string password)
        {
            await SignIn();
            var options = new JoinSessionOptions { Password = string.IsNullOrEmpty(password) ? null : password }.WithNetworkHandler(new RelayNetworkHandler());
            Current = await MultiplayerService.Instance.JoinSessionByIdAsync(id, options);
            Watch(Current);
        }

        private static void Watch(ISession s)
        {
            s.Deleted += () => OnEnded(s);
            s.RemovedFromSession += () => OnEnded(s);
            s.PlayerHasLeft += OnPlayerLeft;
            BrowserSupport.SetLeaveRequest(s.IsHost, s.Id, PlayerId, AuthenticationService.Instance.AccessToken);
        }

        // The host deleted the lobby (or removed us): back to the menu
        private static void OnEnded(ISession s)
        {
            if (Current != s || s.IsHost) return;
            Current = null;
            BrowserSupport.ClearLeaveRequest();
            Ended?.Invoke();
        }

        // Host: a player left the lobby (closed their tab, quit, or left): drop their connection now rather than
        // waiting for it to time out
        private static void OnPlayerLeft(string playerId)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || !nm.IsServer || !clientOf.TryGetValue(playerId, out ulong client) || client == nm.LocalClientId) return;
            if (nm.ConnectedClients.ContainsKey(client)) nm.DisconnectClient(client);
        }

        /// <summary>Host: remembers which lobby player a new connection is (from its connection data).</summary>
        public static void RegisterConnection(ulong clientId, string playerId)
        {
            if (string.IsNullOrEmpty(playerId)) return;
            clientOf[playerId] = clientId;
            playerOf[clientId] = playerId;
        }

        /// <summary>Host: a connection dropped (lost or timed out): take that player out of the lobby so the list is right.</summary>
        public static void ConnectionLost(ulong clientId)
        {
            if (!playerOf.TryGetValue(clientId, out var playerId)) return;
            playerOf.Remove(clientId);
            clientOf.Remove(playerId);
            if (Current is IHostSession host && host.IsHost) _ = Remove(host, playerId);
        }

        private static async Task Remove(IHostSession host, string playerId)
        {
            try { await host.RemovePlayerAsync(playerId); }
            catch (Exception e) { Debug.Log($"[Lobby] removing a player: {e.Message}"); } // already gone is fine
        }

        /// <summary>The page's leave request needs a fresh sign-in token (they last an hour).</summary>
        public static void RefreshLeaveRequest()
        {
            if (Current != null) BrowserSupport.SetLeaveRequest(Current.IsHost, Current.Id, PlayerId, AuthenticationService.Instance.AccessToken);
        }

        /// <summary>Leaves the lobby (the host's lobby is deleted). Safe to call when not in one.</summary>
        public static async Task Leave()
        {
            var s = Current;
            Current = null;
            clientOf.Clear();
            playerOf.Clear();
            BrowserSupport.ClearLeaveRequest();
            if (s == null) return;
            try
            {
                if (s.IsHost && s is IHostSession host) await host.DeleteAsync();
                else await s.LeaveAsync();
            }
            catch (Exception e) { Debug.Log($"[Lobby] leaving: {e.Message}"); } // already gone is fine
        }

        /// <summary>The host shows in the list whether a match is on (sent only when it changes).</summary>
        public static void ReportMatch(bool on)
        {
            if (!(Current is IHostSession host) || !host.IsHost || on == matchOnSent) return;
            matchOnSent = on;
            host.SetProperty(KeyMatch, new SessionProperty(on ? "1" : "0"));
            _ = Save(host);
        }

        private static async Task Save(IHostSession host)
        {
            try { await host.SavePropertiesAsync(); }
            catch (Exception e) { Debug.Log($"[Lobby] saving: {e.Message}"); matchOnSent = !matchOnSent; } // try again next change
        }

        /// <summary>A short message for the menu (pixel font: capitals and simple symbols).</summary>
        public static string Explain(Exception e)
        {
            for (var x = e; x != null; x = x.InnerException)
            {
                if (x is LobbyServiceException lobby)
                    switch (lobby.Reason)
                    {
                        case LobbyExceptionReason.IncorrectPassword: return "WRONG PASSWORD";
                        case LobbyExceptionReason.LobbyFull: return "THAT LOBBY IS FULL";
                        case LobbyExceptionReason.LobbyNotFound:
                        case LobbyExceptionReason.EntityNotFound: return "THAT LOBBY IS GONE";
                        case LobbyExceptionReason.RateLimited: return "TOO FAST, TRY AGAIN IN A MOMENT";
                    }
                if (x is SessionException session)
                    switch (session.Error)
                    {
                        case SessionError.SessionNotFound:
                        case SessionError.SessionDeleted: return "THAT LOBBY IS GONE";
                        case SessionError.RateLimitExceeded: return "TOO FAST, TRY AGAIN IN A MOMENT";
                    }
                // Some lobby errors arrive only as text (e.g. "password does not match" with no reason code)
                string text = x.Message.ToLowerInvariant();
                if (text.Contains("password")) return "WRONG PASSWORD";
                if (text.Contains("lobby is full") || text.Contains("no available slots")) return "THAT LOBBY IS FULL";
                if (x is AuthenticationException || x is ServicesInitializationException) return "CANNOT REACH THE GAME SERVICES";
                if (x is RequestFailedException r && r.ErrorCode == CommonErrorCodes.TransportError) return "NO INTERNET CONNECTION";
            }
            Debug.LogWarning($"[Lobby] {e}");
            return "SOMETHING WENT WRONG, TRY AGAIN";
        }
    }
}
