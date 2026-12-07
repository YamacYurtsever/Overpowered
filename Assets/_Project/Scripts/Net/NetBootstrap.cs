using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Starts and stops the connection. The menu hosts and joins lobbies (OnlineLobby, through Relay). Command line:
    /// -host, or -join &lt;ip&gt;, plus -name &lt;name&gt;, skip the menu and connect by direct IP (LAN tests, desktop only).
    /// Esc leaves the game.
    /// </summary>
    public class NetBootstrap : MonoBehaviour
    {
        [SerializeField] private ushort port = 7777;

        private const string NameKey = "playerName";

        /// <summary>The name this machine plays under (letters, digits and a few symbols, up to 12 characters).</summary>
        public static string LocalName { get; set; } = "PLAYER";

        public static string Clean(string raw)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in raw.ToUpperInvariant())
                if (sb.Length < 12 && (char.IsLetterOrDigit(c) && c < 128 || c == ' ' || c == '-' || c == '.' || c == '!')) sb.Append(c);
            string result = sb.ToString().Trim();
            return result.Length == 0 ? "PLAYER" : result;
        }

        public static string SavedName => PlayerPrefs.GetString(NameKey, "PLAYER");
        public static void SaveName(string name) { LocalName = Clean(name); PlayerPrefs.SetString(NameKey, LocalName); }

        private void Start()
        {
            LocalName = Clean(SavedName);
            NetworkManager.Singleton.OnClientDisconnectCallback += OnDisconnected;
            OnlineLobby.Ended += OnLobbyEnded;
            Application.wantsToQuit += WantsToQuit;
            NetworkManager.Singleton.NetworkConfig.ConnectionApproval = true;
            NetworkManager.Singleton.ConnectionApprovalCallback = Approve;

            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) // the port first, so it applies whatever the order
                if (args[i] == "-port" && ushort.TryParse(args[i + 1], out ushort p)) port = p;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-name" && i + 1 < args.Length) LocalName = Clean(args[i + 1]);
                else if (args[i] == "-agent" && i + 1 < args.Length) AgentCatalog.Selected = AgentCatalog.IndexOf(args[i + 1].ToLowerInvariant());
            }
            for (int i = 0; i < args.Length; i++) // after the name and agent, so their order on the line does not matter
            {
                if (args[i] == "-host") StartHost();
                else if (args[i] == "-join") StartClient(i + 1 < args.Length ? args[i + 1] : "127.0.0.1");
                else if (args[i] == "-lobbyhost" && !lobbyArgsUsed) HostLobbyFromArgs(i + 1 < args.Length ? args[i + 1] : "TEST", Arg(args, "-password"));
                else if (args[i] == "-lobbyjoin" && !lobbyArgsUsed) JoinLobbyFromArgs(i + 1 < args.Length ? args[i + 1] : "", Arg(args, "-password"));
            }
            lobbyArgsUsed = true; // the scene reloads on leaving: the lobby test options act once per launch
        }

        private static bool lobbyArgsUsed;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { lobbyArgsUsed = false; IsSolo = false; IsLan = false; } // once per launch, and once per Play session in the Editor

        /// <summary>This game is solo practice (PLAY SOLO): nobody else can join, so there is no waiting for players.</summary>
        public static bool IsSolo { get; private set; }

        /// <summary>This machine hosts a LAN game (announced on the local network by LanDiscovery).</summary>
        public static bool IsLan { get; private set; }
        public static string LanName { get; private set; } = "";
        public static ushort LanPort { get; private set; }

        /// <summary>The menu's browser path marks a solo game it started through a lobby.</summary>
        public static void MarkSolo() => IsSolo = true;

        private static string Arg(string[] args, string key)
        {
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == key) return args[i + 1];
            return null;
        }

        // Test options: -lobbyhost <name> makes a lobby; -lobbyjoin <name> joins the first listed lobby whose name has
        // <name> in it (it keeps looking for 30 s). Both take -password <password>.
        private async void HostLobbyFromArgs(string lobbyName, string password)
        {
            try { Prepare(); await OnlineLobby.Host(lobbyName.ToUpperInvariant(), password); Debug.Log($"[Lobby] hosting {lobbyName}"); }
            catch (System.Exception e) { Debug.LogWarning($"[Lobby] could not host: {OnlineLobby.Explain(e)}"); }
        }

        private async void JoinLobbyFromArgs(string part, string password)
        {
            float until = Time.realtimeSinceStartup + 30f;
            while (this != null && Time.realtimeSinceStartup < until)
            {
                try
                {
                    foreach (var e in await OnlineLobby.List())
                        if (e.Name.Contains(part.ToUpperInvariant()))
                        {
                            Prepare();
                            await OnlineLobby.Join(e.Id, password);
                            Debug.Log($"[Lobby] joined {e.Name}");
                            return;
                        }
                }
                catch (System.Exception e) { Debug.LogWarning($"[Lobby] could not join: {OnlineLobby.Explain(e)}"); return; }
                await System.Threading.Tasks.Task.Delay(3000);
            }
            Debug.LogWarning($"[Lobby] no lobby named {part}");
        }

        // Every connection is accepted. The first byte of its data is the agent it wants to play.
        private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            int index = request.Payload != null && request.Payload.Length > 0 ? request.Payload[0] : 0;
            if (request.Payload != null && request.Payload.Length > 1)
                OnlineLobby.RegisterConnection(request.ClientNetworkId, System.Text.Encoding.UTF8.GetString(request.Payload, 1, request.Payload.Length - 1));
            var agent = AgentCatalog.Get(index);
            // A LAN game has no lobby service to keep it at 8: the host turns away the ninth
            if (IsLan && NetworkManager.Singleton.ConnectedClientsIds.Count >= OnlineLobby.MaxPlayers)
            {
                response.Approved = false;
                response.Reason = "FULL";
                response.Pending = false;
                return;
            }
            response.Approved = true;
            response.CreatePlayerObject = true;
            if (agent != null && agent.prefab != null) response.PlayerPrefabHash = agent.prefab.GetComponent<NetworkObject>().PrefabIdHash;
            response.Pending = false;
        }

        private void OnDestroy()
        {
            if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnClientDisconnectCallback -= OnDisconnected;
            OnlineLobby.Ended -= OnLobbyEnded;
            Application.wantsToQuit -= WantsToQuit;
        }

        // The connection dropped (host left, kicked, or the join failed): back to the menu with a fresh scene
        private async void OnDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsServer && clientId != nm.LocalClientId) { OnlineLobby.ConnectionLost(clientId); return; }
            if (nm == null || nm.IsServer || clientId != nm.LocalClientId) return;
            await OnlineLobby.Leave();
            BackToMenu();
        }

        // The host closed the lobby: leave the match too
        private void OnLobbyEnded() => Leave();

        // Quitting the desktop app while in a lobby: leave it first (at most 3 s), then quit. A browser tab cannot
        // wait, so the page sends the leave request itself as it closes (BrowserSupport).
        private bool quitting;
        private bool WantsToQuit()
        {
            if (quitting || !OnlineLobby.InLobby) return true;
            quitting = true;
            QuitAfterLeaving();
            return false;
        }

        private async void QuitAfterLeaving()
        {
            await System.Threading.Tasks.Task.WhenAny(OnlineLobby.Leave(), System.Threading.Tasks.Task.Delay(3000));
            Application.Quit();
        }

        private bool leaving;

        /// <summary>Leave the game and return to the menu. In a lobby the lobby closes the connection (the host's lobby
        /// is deleted, which disconnects everyone in it).</summary>
        public async void Leave()
        {
            if (leaving) return;
            leaving = true;
            await OnlineLobby.Leave();
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening && !nm.ShutdownInProgress) nm.Shutdown();
            BackToMenu();
        }

        private void OnApplicationQuit() { _ = OnlineLobby.Leave(); } // the Editor stopping Play mode: best effort
        private float nextTokenRefresh;

        private void BackToMenu() => UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);

        private float nextReport;

        /// <summary>With -netlog, prints what this machine sees every 2 seconds. For automated tests.</summary>
        private void Update()
        {
            if (OnlineLobby.InLobby && Time.unscaledTime >= nextTokenRefresh)
            {
                nextTokenRefresh = Time.unscaledTime + 60f;
                OnlineLobby.RefreshLeaveRequest();
            }
            if (MatchManager.Instance != null && MatchManager.Instance.IsSpawned)
                OnlineLobby.ReportMatch(MatchManager.Instance.State == MatchState.Countdown || MatchManager.Instance.State == MatchState.Playing);
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame
                && !CharacterSelect.IsOpen && !CharacterSelect.ClosedThisFrame
                && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) Leave();

            if (Time.unscaledTime < nextReport || !System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-netlog")) return;
            nextReport = Time.unscaledTime + 2f;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;
            var sb = new System.Text.StringBuilder("NETLOG");
            sb.Append($" fps={1f / Mathf.Max(0.0001f, Time.smoothDeltaTime):0}");
            if (!nm.IsServer) sb.Append($" rtt={nm.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId)}ms");
            foreach (var h in FindObjectsByType<Health>(FindObjectsSortMode.None))
                sb.Append($" | {h.name} o={h.OwnerClientId} hp={h.Current:0} pos={h.transform.position:0.0}");
            foreach (var p in NetPlayer.All) sb.Append($" || agent o={p.OwnerClientId} {p.AgentId}");
            sb.Append($" || bubbles={BubbleKit.TotalCount} mountains={Mountain.All.Count}");
            foreach (var f in FindObjectsByType<Fervor>(FindObjectsSortMode.None))
                sb.Append($" || fervor o={f.OwnerClientId} active={f.Active}");
            foreach (var k in FindObjectsByType<VerseKit>(FindObjectsSortMode.None)) sb.Append($" || verses={k.Count}");
            foreach (var b in FindObjectsByType<Bag>(FindObjectsSortMode.None))
                sb.Append($" || bag owner={b.OwnerClientId} has={b.HasBag} n={b.Count} ${b.Money} next={b.NextValue}");
            sb.Append($" || groundCards={GroundCard.All.Count} outlines={OutlineSettings.Enabled}");
            if (TileWorld.Instance != null)
            {
                int fields = 0, tracks = 0, warned = 0, burning = 0, exploding = 0;
                foreach (var p in NetPlayer.All)
                {
                    fields += TileWorld.Instance.CountOwned(p.OwnerClientId, TileData.Field);
                    tracks += TileWorld.Instance.CountOwned(p.OwnerClientId, TileData.Track);
                }
                var cells = new System.Collections.Generic.List<Vector2Int>();
                foreach (var p in NetPlayer.All)
                    for (byte k = 0; k <= 1; k++)
                    {
                        TileWorld.Instance.Owned(p.OwnerClientId, k, cells, TileData.Warning); warned += cells.Count;
                        TileWorld.Instance.Owned(p.OwnerClientId, k, cells, TileData.Burning); burning += cells.Count;
                        TileWorld.Instance.Owned(p.OwnerClientId, k, cells, TileData.Exploding); exploding += cells.Count;
                    }
                sb.Append($" || tiles={TileWorld.Instance.Count} fields={fields} tracks={tracks} warned={warned} burning={burning} exploding={exploding}");
            }
            if (BreakableWalls.Instance != null) sb.Append($" || brokenWalls={BreakableWalls.Instance.BrokenCount}/{WallBlock.All.Count}");
            foreach (var p in NetPlayer.All)
            {
                var c = p.GetComponent<Concealment>();
                var r = p.GetComponent<CartRider>();
                sb.Append($" || seen o={p.OwnerClientId} hidden={(c != null && c.Hidden)} riding={(r != null && r.Riding)}");
                var w = p.GetComponent<SickleHammer>();
                if (w != null) sb.Append($" momentum={w.Momentum} hammerNext={w.HammerNext}");
            }
            if (NetPlayer.Local != null)
            {
                sb.Append(" || myCooldowns");
                foreach (var c in NetPlayer.Local.GetComponents<ISkillCooldown>()) sb.Append($" {c.GetType().Name}={c.CooldownRemaining:0.0}");
            }
            if (MatchManager.Instance != null) sb.Append($" || match={MatchManager.Instance.State} alive={MatchManager.Instance.Alive} winner={MatchManager.Instance.Winner}");
            if (AudioManager.Instance != null) { sb.Append(" || sounds"); foreach (var kv in AudioManager.Instance.PlayCounts) sb.Append($" {kv.Key}={kv.Value}"); }
            Debug.Log(sb.ToString());
        }

        /// <summary>-host: a LAN game under this player's name.</summary>
        public void StartHost() => StartLan(LocalName + "'S GAME");

        /// <summary>Hosts a LAN game: other desktop copies on the local network see it in their list and connect
        /// straight to this computer (no internet needed). The next port is tried if another copy uses one.</summary>
        public bool StartLan(string gameName)
        {
            Prepare();
            var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
            for (ushort p = port; p < port + 5; p++)
            {
                utp.SetConnectionData("0.0.0.0", p, "0.0.0.0");
                if (!NetworkManager.Singleton.StartHost()) continue;
                IsLan = true;
                LanName = gameName;
                LanPort = p;
                return true;
            }
            Debug.LogWarning("[LAN] could not start");
            return false;
        }

        /// <summary>Playing alone on the desktop: a host only this computer can reach (works offline). The next port
        /// is tried if another copy of the game already uses one.</summary>
        public void StartSolo()
        {
            Prepare();
            IsSolo = true;
            var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
            for (ushort p = port; p < port + 5; p++)
            {
                utp.SetConnectionData("127.0.0.1", p, "127.0.0.1");
                if (NetworkManager.Singleton.StartHost()) return;
            }
            Debug.LogWarning("[Solo] could not start");
        }

        /// <summary>Direct IP join (LAN tests and -join).</summary>
        public void StartClient(string ip) => StartClient(ip, port);

        /// <summary>Joins a LAN game from the list (or a direct IP).</summary>
        public void StartClient(string ip, ushort gamePort)
        {
            Prepare();
            NetworkManager.Singleton.GetComponent<UnityTransport>().SetConnectionData(ip, gamePort, "0.0.0.0");
            NetworkManager.Singleton.StartClient();
        }

        /// <summary>Settings every connection needs, direct or through a lobby: the agent this machine plays and the
        /// test options. The lobby sets the transport's address itself.</summary>
        public void Prepare()
        {
            IsSolo = false;
            IsLan = false;
            var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
#if UNITY_WEBGL && !UNITY_EDITOR
            utp.UseWebSockets = true; // a browser can only reach Relay over secure WebSockets
#endif
            utp.DisconnectTimeoutMS = 10000; // a player who vanished (closed the tab, lost the connection) is dropped after 10 s
            // The agent this machine plays, then its lobby player id (so the host can match the connection to the lobby)
            var id = System.Text.Encoding.UTF8.GetBytes(OnlineLobby.PlayerId);
            var data = new byte[1 + id.Length];
            data[0] = (byte)AgentCatalog.Selected;
            System.Array.Copy(id, 0, data, 1, id.Length);
            NetworkManager.Singleton.NetworkConfig.ConnectionData = data;

            // Test options: -lag <ms> and -loss <percent> make this machine's connection worse (development builds and the Editor only)
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = System.Environment.GetCommandLineArgs();
            int lag = 0, loss = 0;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-lag") int.TryParse(args[i + 1], out lag);
                if (args[i] == "-loss") int.TryParse(args[i + 1], out loss);
            }
            if (lag > 0 || loss > 0) utp.SetDebugSimulatorParameters(lag, lag / 5, loss);
#endif
        }
    }
}
