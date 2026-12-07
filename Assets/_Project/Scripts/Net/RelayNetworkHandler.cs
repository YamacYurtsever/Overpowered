using System.Threading;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Starts and stops the scene's NetworkManager for a lobby, on the Relay spot the lobby got. Used instead of the
    /// services' built-in handler so the transport always matches the Relay protocol (WebSockets in a browser, and in
    /// the Editor while the platform is Web; DTLS on desktop), which the built-in one leaves to the transport's
    /// settings. The creator of a lobby hosts; everyone else joins as a client.
    /// </summary>
    public class RelayNetworkHandler : INetworkHandler
    {
        private const float ConnectTimeout = 15f;

        public Task StartAsync(NetworkConfiguration configuration) => StartAsync(configuration, CancellationToken.None);

        public async Task StartAsync(NetworkConfiguration configuration, CancellationToken cancellationToken)
        {
            var nm = NetworkManager.Singleton;
            if (nm == null) throw new SessionException("No NetworkManager in the scene", SessionError.NetworkManagerNotInitialized, null);
            if (nm.IsListening) return;
            if (configuration.Type != NetworkType.Relay) throw new SessionException("Lobbies here use Relay", SessionError.InvalidNetworkConfig, null);

            var utp = nm.GetComponent<UnityTransport>();
            utp.UseWebSockets = configuration.RelayServerData.IsWebSocket != 0; // WebSockets in a browser, DTLS on desktop
            utp.SetRelayServerData(configuration.RelayServerData);
            bool hosting = configuration.Role != NetworkRole.Client; // a Relay "server" is the player who made the lobby
            if (!(hosting ? nm.StartHost() : nm.StartClient()))
                throw new SessionException("Could not start the connection", SessionError.NetworkManagerStartFailed, null);
            if (hosting) return;

            // A client is ready once the host has let it in
            float until = Time.realtimeSinceStartup + ConnectTimeout;
            while (nm.IsListening && !nm.IsConnectedClient && Time.realtimeSinceStartup < until)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
            }
            if (!nm.IsConnectedClient)
            {
                if (nm.IsListening) nm.Shutdown();
                throw new SessionException("Could not reach the host", SessionError.NetworkManagerStartFailed, null);
            }
        }

        public Task StopAsync()
        {
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening && !nm.ShutdownInProgress) nm.Shutdown();
            return Task.CompletedTask;
        }
    }
}
