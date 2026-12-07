using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// What the web build needs from the page (Plugins/WebGL/Browser.jslib): no browser menu on right click, and
    /// whether the tab is hidden. Everywhere else these do nothing.
    /// </summary>
    public static class BrowserSupport
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern void OverpoweredBlockContextMenu();
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern int OverpoweredTabHidden();
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern void OverpoweredSetLeave(string url, string token);
        public static bool IsBrowser => true;
        public static bool TabHidden => OverpoweredTabHidden() != 0;
#else
        private static void OverpoweredBlockContextMenu() { }
        private static void OverpoweredSetLeave(string url, string token) { }
        public static bool IsBrowser => false;
        public static bool TabHidden => false;
#endif

        private const string LobbyApi = "https://lobby.services.api.unity.com/v1/";

        /// <summary>What the page sends to the lobby service if the tab closes: the host deletes its lobby, a player
        /// leaves it. A closing tab cannot wait for the game, so the page sends it on its own (a keepalive request).</summary>
        public static void SetLeaveRequest(bool host, string lobbyId, string playerId, string token)
        {
            if (string.IsNullOrEmpty(lobbyId) || string.IsNullOrEmpty(token)) return;
            OverpoweredSetLeave(host ? LobbyApi + lobbyId : LobbyApi + lobbyId + "/players/" + playerId, token);
        }

        public static void ClearLeaveRequest() => OverpoweredSetLeave("", "");

        // A hidden tab gets no animation frames, so a browser host would freeze the match for everyone. With a
        // target frame rate the web player runs on a timer instead, which keeps going in a hidden tab that plays sound
        // (the game's music). Only while hosting and hidden: in a visible tab animation frames are smoother.
        private static bool hiddenHost;

        private class Watcher : MonoBehaviour
        {
            private void Update()
            {
                var nm = Unity.Netcode.NetworkManager.Singleton;
                bool want = nm != null && nm.IsServer && TabHidden;
                if (want == hiddenHost) return;
                hiddenHost = want;
                Application.targetFrameRate = want ? 60 : -1;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            OverpoweredBlockContextMenu();
            Application.runInBackground = true; // keep simulating when the tab or window loses focus
            if (IsBrowser && Object.FindAnyObjectByType<Watcher>() == null)
            {
                var go = new GameObject("Browser Watcher");
                Object.DontDestroyOnLoad(go);
                go.AddComponent<Watcher>();
            }
        }
    }
}
