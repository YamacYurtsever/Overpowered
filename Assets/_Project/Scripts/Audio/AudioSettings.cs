using System;
using UnityEngine;

namespace Overpowered
{
    /// <summary>Volume options, saved between runs.</summary>
    public static class GameAudioSettings
    {
        public static event Action Changed;

        public static float SoundVolume
        {
            get => PlayerPrefs.GetFloat("soundVolume", 0.8f);
            set { PlayerPrefs.SetFloat("soundVolume", Mathf.Clamp01(value)); Changed?.Invoke(); }
        }

        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat("musicVolume", 0.5f);
            set { PlayerPrefs.SetFloat("musicVolume", Mathf.Clamp01(value)); Changed?.Invoke(); }
        }

        public static bool Muted
        {
            get => PlayerPrefs.GetInt("muted", 0) == 1;
            set { PlayerPrefs.SetInt("muted", value ? 1 : 0); Changed?.Invoke(); }
        }
    }
}
