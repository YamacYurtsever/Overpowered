using System;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Player option: show the colored outlines or not. Saved between runs.</summary>
    public static class OutlineSettings
    {
        private const string Key = "outlines";
        private static int state = -1;

        public static event Action Changed;

        public static bool Enabled
        {
            get
            {
                if (state < 0) state = PlayerPrefs.GetInt(Key, 1);
                return state == 1;
            }
            set
            {
                state = value ? 1 : 0;
                PlayerPrefs.SetInt(Key, state);
                Changed?.Invoke();
            }
        }

        public static void Toggle() => Enabled = !Enabled;
    }
}
