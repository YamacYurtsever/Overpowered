using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Starts and stops the connection. The menu screen calls Host / Join. Command line: -host, or -join &lt;ip&gt;, plus
    /// -name &lt;name&gt;, skip the menu. Esc leaves the game.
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
            }
        }

        // Every connection is accepted. The first byte of its data is the agent it wants to play.
        private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            int index = request.Payload != null && request.Payload.Length > 0 ? request.Payload[0] : 0;
            var agent = AgentCatalog.Get(index);
            response.Approved = true;
            response.CreatePlayerObject = true;
            if (agent != null && agent.prefab != null) response.PlayerPrefabHash = agent.prefab.GetComponent<NetworkObject>().PrefabIdHash;
            response.Pending = false;
        }

        private void OnDestroy()
        {
            if (NetworkManager.Singleton != null) NetworkManager.Singleton.OnClientDisconnectCallback -= OnDisconnected;
        }

        // The connection dropped (host left, kicked, or the join failed): back to the menu with a fresh scene
        private void OnDisconnected(ulong clientId)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || nm.IsServer || clientId != nm.LocalClientId) return;
            BackToMenu();
        }

        /// <summary>Leave the game and return to the menu.</summary>
        public void Leave()
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening) nm.Shutdown();
            BackToMenu();
        }

        private void BackToMenu() => UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);

        private float nextReport;

        /// <summary>With -netlog, prints what this machine sees every 2 seconds. For automated tests.</summary>
        private void Update()
        {
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame
                && !CharacterSelect.IsOpen && !CharacterSelect.ClosedThisFrame
                && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening) Leave();

            if (Time.unscaledTime < nextReport || !System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-netlog")) return;
            nextReport = Time.unscaledTime + 2f;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;
            var sb = new System.Text.StringBuilder("NETLOG");
            foreach (var h in FindObjectsByType<Health>(FindObjectsSortMode.None))
                sb.Append($" | {h.name} o={h.OwnerClientId} hp={h.Current:0} pos={h.transform.position:0.0}");
            foreach (var p in NetPlayer.All) sb.Append($" || agent o={p.OwnerClientId} {p.AgentId}");
            sb.Append($" || bubbles={BubbleKit.TotalCount} mountains={Mountain.All.Count}");
            foreach (var v in FindObjectsByType<Vanish>(FindObjectsSortMode.None))
            {
                int shown = 0;
                foreach (var r in v.GetComponentsInChildren<Renderer>()) if (r.enabled) shown++;
                sb.Append($" || vanish o={v.OwnerClientId} invisible={v.Invisible} shownRenderers={shown}");
            }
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

        public void StartHost()
        {
            Configure("0.0.0.0");
            NetworkManager.Singleton.StartHost();
        }

        public void StartClient(string ip)
        {
            Configure(ip);
            NetworkManager.Singleton.StartClient();
        }

        private void Configure(string ip)
        {
            var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
            utp.SetConnectionData(ip, port, "0.0.0.0");
            NetworkManager.Singleton.NetworkConfig.ConnectionData = new[] { (byte)AgentCatalog.Selected };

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
