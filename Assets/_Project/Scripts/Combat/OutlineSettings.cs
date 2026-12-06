using System;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Show the colored outlines or not. The host decides for everyone: in a game the value comes from the match,
    /// and only the host can change it. Outside a game (the menu) it is the saved local preference, which becomes
    /// the setting when you host.
    /// </summary>
    public static class OutlineSettings
    {
        private const string Key = "outlines";

        public static event Action Changed;

        /// <summary>The saved choice on this machine (used on the menu, and as the starting value when hosting).</summary>
        public static bool LocalPreference
        {
            get => PlayerPrefs.GetInt(Key, 1) == 1;
            set { PlayerPrefs.SetInt(Key, value ? 1 : 0); Changed?.Invoke(); }
        }

        private static bool InGame => MatchManager.Instance != null && MatchManager.Instance.IsSpawned;

        public static bool Enabled => InGame ? MatchManager.Instance.OutlinesOn : LocalPreference;

        /// <summary>Flips the setting. In a game only the host can.</summary>
        public static void Toggle()
        {
            if (!InGame) { LocalPreference = !LocalPreference; return; }
            if (!MatchManager.Instance.IsServer) return;
            bool next = !MatchManager.Instance.OutlinesOn;
            PlayerPrefs.SetInt(Key, next ? 1 : 0);
            MatchManager.Instance.SetOutlines(next);
        }

        /// <summary>The match's value changed (called by the match manager).</summary>
        public static void Notify() => Changed?.Invoke();
    }
}
