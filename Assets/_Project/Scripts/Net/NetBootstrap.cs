using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Temporary Host / Join screen (a real menu comes later). Command line: -host, or -join &lt;ip&gt;, to skip the buttons.
    /// </summary>
    public class NetBootstrap : MonoBehaviour
    {
        [SerializeField] private ushort port = 7777;

        private string address = "127.0.0.1";

        private void Start()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-host") StartHost();
                else if (args[i] == "-join") StartClient(i + 1 < args.Length ? args[i + 1] : address);
            }
        }

        private float nextReport;

        /// <summary>With -netlog, prints what this machine sees every 2 seconds. For automated tests.</summary>
        private void Update()
        {
            if (Time.unscaledTime < nextReport || !System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-netlog")) return;
            nextReport = Time.unscaledTime + 2f;
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening) return;
            var sb = new System.Text.StringBuilder("NETLOG");
            foreach (var h in FindObjectsByType<Health>(FindObjectsSortMode.None))
                sb.Append($" | {h.name} o={h.OwnerClientId} hp={h.Current:0} pos={h.transform.position:0.0}");
            foreach (var b in FindObjectsByType<Bag>(FindObjectsSortMode.None))
                sb.Append($" || bag owner={b.OwnerClientId} has={b.HasBag} n={b.Count} ${b.Money} next={b.NextValue}");
            sb.Append($" || groundCards={GroundCard.All.Count}");
            if (MatchManager.Instance != null) sb.Append($" || match={MatchManager.Instance.State} alive={MatchManager.Instance.Alive} winner={MatchManager.Instance.Winner}");
            Debug.Log(sb.ToString());
        }

        private void StartHost()
        {
            Configure("0.0.0.0");
            NetworkManager.Singleton.StartHost();
        }

        private void StartClient(string ip)
        {
            Configure(ip);
            NetworkManager.Singleton.StartClient();
        }

        private void Configure(string ip)
        {
            var utp = NetworkManager.Singleton.GetComponent<UnityTransport>();
            utp.SetConnectionData(ip, port, "0.0.0.0");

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

        private void OnGUI()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) return;

            GUI.matrix = Matrix4x4.Scale(Vector3.one * (Screen.height / 540f));
            if (nm.IsListening)
            {
                string role = nm.IsHost ? "HOST" : "CLIENT";
                GUI.Label(new Rect(8, 120, 300, 20), $"{role}  players: {nm.ConnectedClientsIds.Count}");
                if (GUI.Button(new Rect(8, 142, 90, 22), "Disconnect")) nm.Shutdown();
                return;
            }

            GUILayout.BeginArea(new Rect(240, 180, 160, 140), GUI.skin.box);
            if (GUILayout.Button("Host")) StartHost();
            address = GUILayout.TextField(address);
            if (GUILayout.Button("Join")) StartClient(address);
            GUILayout.EndArea();
        }
    }
}
