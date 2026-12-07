using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// LAN games for the desktop apps: a LAN host announces its game on the local network about once a second (a UDP
    /// broadcast), and copies of the game showing the menu listen for those announcements, so LAN games show in the
    /// lobby list by themselves with no address to type. Joining one connects straight to the host's computer (no
    /// Relay, no internet). Browsers cannot send or receive these, so none of this runs in a browser.
    /// </summary>
    public class LanDiscovery : MonoBehaviour
    {
        public const int DiscoveryPort = 47777;
        private const string Magic = "OVERPOWERED-LAN-1";
        private const float AnnounceEvery = 1f, ForgetAfter = 3.5f;

        private struct Seen { public OnlineLobby.Entry Entry; public float At; }

        private static readonly Dictionary<string, Seen> seen = new Dictionary<string, Seen>();
        private static readonly List<OnlineLobby.Entry> games = new List<OnlineLobby.Entry>();

        /// <summary>LAN games heard recently, by name.</summary>
        public static IReadOnlyList<OnlineLobby.Entry> Games => games;

        private UdpClient listener, sender;
        private float nextAnnounce, nextBindTry;
        private readonly string instanceId = Guid.NewGuid().ToString("N").Substring(0, 12);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            seen.Clear();
            games.Clear();
            if (BrowserSupport.IsBrowser || FindAnyObjectByType<LanDiscovery>() != null) return;
            var go = new GameObject("LAN Discovery");
            DontDestroyOnLoad(go);
            go.AddComponent<LanDiscovery>();
        }

        private void Update()
        {
            var nm = NetworkManager.Singleton;
            bool hosting = nm != null && nm.IsServer && nm.IsListening && NetBootstrap.IsLan;
            if (hosting && Time.unscaledTime >= nextAnnounce) { nextAnnounce = Time.unscaledTime + AnnounceEvery; Announce(nm); }

            // Listen only while the menu is up (two copies on one computer then rarely fight over the port)
            if (MenuScreen.Showing) Listen();
            else if (listener != null) { CloseListener(); seen.Clear(); games.Clear(); }
        }

        private void Announce(NetworkManager nm)
        {
            try
            {
                if (sender == null) sender = new UdpClient { EnableBroadcast = true };
                string text = string.Join("\n", Magic, instanceId, Application.version, NetBootstrap.LanName, NetBootstrap.LocalName,
                    nm.ConnectedClientsIds.Count, OnlineLobby.MaxPlayers, MatchOn() ? "1" : "0", NetBootstrap.LanPort);
                byte[] data = Encoding.UTF8.GetBytes(text);
                sender.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
                sender.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, DiscoveryPort)); // another copy on this computer
            }
            catch (Exception e) { Debug.Log($"[LAN] announcing: {e.Message}"); }
        }

        private static bool MatchOn()
        {
            var m = MatchManager.Instance;
            return m != null && m.IsSpawned && (m.State == MatchState.Countdown || m.State == MatchState.Playing);
        }

        private void Listen()
        {
            if (listener == null)
            {
                if (Time.unscaledTime < nextBindTry) return;
                nextBindTry = Time.unscaledTime + 2f;
                try
                {
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    socket.Bind(new IPEndPoint(IPAddress.Any, DiscoveryPort));
                    listener = new UdpClient { Client = socket };
                }
                catch (Exception e) { Debug.Log($"[LAN] listening: {e.Message}"); CloseListener(); return; }
            }

            try
            {
                while (listener.Available > 0)
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    Read(listener.Receive(ref from), from.Address);
                }
            }
            catch (Exception e) { Debug.Log($"[LAN] reading: {e.Message}"); CloseListener(); }

            // Forget hosts that went quiet, and rebuild the list
            games.Clear();
            var gone = new List<string>();
            foreach (var kv in seen)
                if (Time.unscaledTime - kv.Value.At > ForgetAfter) gone.Add(kv.Key);
                else games.Add(kv.Value.Entry);
            foreach (var k in gone) seen.Remove(k);
            games.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        }

        private void Read(byte[] data, IPAddress from)
        {
            string[] f = Encoding.UTF8.GetString(data).Split('\n');
            if (f.Length < 9 || f[0] != Magic || f[1] == instanceId) return; // not ours, or our own announcement
            if (!int.TryParse(f[5], out int players) || !int.TryParse(f[6], out int max) || !ushort.TryParse(f[8], out ushort port)) return;
            // The same host can be heard twice (network and loopback): keep one, preferring its network address
            if (seen.TryGetValue(f[1], out var old) && IPAddress.IsLoopback(from) && !IPAddress.IsLoopback(IPAddress.Parse(old.Entry.Address)))
                from = IPAddress.Parse(old.Entry.Address);
            seen[f[1]] = new Seen
            {
                At = Time.unscaledTime,
                Entry = new OnlineLobby.Entry
                {
                    Id = f[1],
                    Name = Clip(f[3], 20),
                    Host = Clip(f[4], 12),
                    Players = players,
                    Max = max,
                    MatchOn = f[7] == "1",
                    OtherVersion = f[2] != Application.version,
                    Lan = true,
                    Address = from.ToString(),
                    Port = port,
                },
            };
        }

        private static string Clip(string s, int max) => s.Length > max ? s.Substring(0, max) : s;

        private void CloseListener()
        {
            try { listener?.Close(); } catch { }
            listener = null;
        }

        private void OnDestroy()
        {
            CloseListener();
            try { sender?.Close(); } catch { }
            sender = null;
        }
    }
}
