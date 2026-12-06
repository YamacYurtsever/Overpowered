using System;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Volume options, saved between runs.</summary>
    public static class GameAudioSettings
    {
        public static event Action Changed;

        // Saved values are read once and kept in memory: two copies of the game on one computer share the saved
        // values live, so reading them every time would make the windows follow each other.
        private static float sound = -1f, music = -1f;
        private static int muted = -1;

        public static float SoundVolume
        {
            get { if (sound < 0f) sound = PlayerPrefs.GetFloat("soundVolume", 0.8f); return sound; }
            set { sound = Mathf.Clamp01(value); PlayerPrefs.SetFloat("soundVolume", sound); Changed?.Invoke(); }
        }

        public static float MusicVolume
        {
            get { if (music < 0f) music = PlayerPrefs.GetFloat("musicVolume", 0.5f); return music; }
            set { music = Mathf.Clamp01(value); PlayerPrefs.SetFloat("musicVolume", music); Changed?.Invoke(); }
        }

        public static bool Muted
        {
            get { if (muted < 0) muted = PlayerPrefs.GetInt("muted", 0); return muted == 1; }
            set { muted = value ? 1 : 0; PlayerPrefs.SetInt("muted", muted); Changed?.Invoke(); }
        }
    }
}
