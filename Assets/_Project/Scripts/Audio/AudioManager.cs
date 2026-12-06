using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Overpowered
{
    /// <summary>
    /// Plays every sound. One-shots come from a small pool, with a random pitch wobble, a volume that fades with
    /// distance from the camera, a pan, and a minimum gap per sound so hundreds of cards cannot turn into noise.
    /// Music is four looping tracks that cross-fade with the match state. Clips live in Resources/Audio.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        private const int PoolSize = 20;
        private const float HearDistance = 20f;

        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        private readonly Dictionary<string, float> minGap = new Dictionary<string, float>
        {
            { "card_land", 0.045f }, { "pickup", 0.05f }, { "hit", 0.04f }, { "hurt", 0.1f },
            { "type", 0.03f }, { "ui_click", 0.05f }, { "elimination", 0.2f },
            { "bubble_pop", 0.03f }, { "bubble_shoot", 0.04f }, { "verse_shoot", 0.04f }, { "swing", 0.05f }, { "deflect", 0.05f },
            { "tile_field", 0.06f }, { "tile_track", 0.06f }, { "track_explode", 0.07f }, { "fire", 0.12f }, { "cart", 0.08f },
        };

        /// <summary>How many times each sound was played (for tests).</summary>
        public readonly Dictionary<string, int> PlayCounts = new Dictionary<string, int>();

        private AudioSource[] pool;
        private AudioSource menu, lobby, fight, drums;
        private float menuV, lobbyV, fightV, drumsV;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("Audio Manager");
            DontDestroyOnLoad(go);
            go.AddComponent<AudioManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                pool[i] = gameObject.AddComponent<AudioSource>();
                pool[i].playOnAwake = false;
                pool[i].spatialBlend = 0f; // it is a 2D game: distance and pan are done by hand
            }

            menu = MakeMusic("music_menu");
            lobby = MakeMusic("music_lobby");
            fight = MakeMusic("music_fight");
            drums = MakeMusic("music_fight_drums");
            double start = AudioSettings.dspTime + 0.2; // start all four together so they stay in step
            foreach (var m in new[] { menu, lobby, fight, drums }) if (m.clip != null) m.PlayScheduled(start);

            Health.AnyDamaged += OnAnyDamaged;
            Health.AnyDied += OnAnyDied;
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            Health.AnyDamaged -= OnAnyDamaged;
            Health.AnyDied -= OnAnyDied;
            Instance = null;
        }

        private AudioSource MakeMusic(string name)
        {
            var src = gameObject.AddComponent<AudioSource>();
            src.clip = Resources.Load<AudioClip>("Audio/" + name);
            src.loop = true;
            src.playOnAwake = false;
            src.volume = 0f;
            return src;
        }

        private AudioClip Clip(string name)
        {
            if (clips.TryGetValue(name, out var c)) return c;
            c = Resources.Load<AudioClip>("Audio/" + name);
            if (c == null) Debug.LogWarning("Missing sound: " + name);
            clips[name] = c;
            return c;
        }

        /// <summary>Plays a sound at a place in the world. Quieter and panned the farther it is from the camera.</summary>
        public static void Play(string name, Vector2 position, float volume = 1f, float pitch = 1f, float pitchWobble = 0.06f)
        {
            if (Instance == null) return;
            var cam = Camera.main;
            float dist = cam != null ? Vector2.Distance(position, cam.transform.position) : 0f;
            float falloff = Mathf.Clamp01(1f - dist / HearDistance);
            float pan = cam != null ? Mathf.Clamp((position.x - cam.transform.position.x) / 12f, -1f, 1f) * 0.6f : 0f;
            Instance.Emit(name, volume * falloff * falloff, pitch, pitchWobble, pan);
        }

        /// <summary>Plays a sound with no position (menus, match announcements).</summary>
        public static void PlayUI(string name, float volume = 1f, float pitch = 1f)
        {
            if (Instance != null) Instance.Emit(name, volume, pitch, 0f, 0f);
        }

        private void Emit(string name, float volume, float pitch, float wobble, float pan)
        {
            float level = volume * GameAudioSettings.SoundVolume;
            if (GameAudioSettings.Muted || level < 0.01f) return;

            float now = Time.unscaledTime;
            if (minGap.TryGetValue(name, out float gap) && lastPlayed.TryGetValue(name, out float last) && now - last < gap) return;
            lastPlayed[name] = now;

            var clip = Clip(name);
            if (clip == null) return;

            AudioSource src = null;
            foreach (var s in pool) if (!s.isPlaying) { src = s; break; }
            if (src == null) return; // too many sounds already

            src.clip = clip;
            src.volume = Mathf.Clamp01(level);
            src.pitch = pitch * (1f + Random.Range(-wobble, wobble));
            src.panStereo = pan;
            src.Play();
            PlayCounts[name] = PlayCounts.TryGetValue(name, out int n) ? n + 1 : 1;
        }

        private void OnAnyDamaged(Health who, float damage)
        {
            // Bigger hits are louder and lower
            Play("hit", who.transform.position, Mathf.Clamp(0.45f + damage / 60f, 0.45f, 1f), Mathf.Clamp(1.25f - damage * 0.008f, 0.7f, 1.2f));
            var net = who.GetComponent<NetworkObject>();
            if (net != null && net.IsOwner && who.GetComponent<NetPlayer>() != null) PlayUI("hurt", 0.6f);
        }

        private void OnAnyDied(Health who) => Play("death", who.transform.position, 0.9f);

        private void Update()
        {
            // Music: pick what should be heard now, then ease toward it
            float menuT = 0f, lobbyT = 0f, fightT = 0f, drumsT = 0f;
            var nm = NetworkManager.Singleton;
            var match = MatchManager.Instance;
            bool online = nm != null && nm.IsListening && match != null && match.IsSpawned;

            if (!online) menuT = 1f;
            else switch (match.State)
            {
                case MatchState.Lobby: lobbyT = 1f; break;
                case MatchState.Ended: lobbyT = 0.7f; break;
                case MatchState.Countdown: fightT = 0.8f; break;
                case MatchState.Playing: fightT = 1f; drumsT = match.Alive <= 3 ? 0.9f : 0f; break;
            }

            float k = 1.5f * Time.unscaledDeltaTime;
            menuV = Mathf.MoveTowards(menuV, menuT, k);
            lobbyV = Mathf.MoveTowards(lobbyV, lobbyT, k);
            fightV = Mathf.MoveTowards(fightV, fightT, k);
            drumsV = Mathf.MoveTowards(drumsV, drumsT, k);

            float master = GameAudioSettings.Muted ? 0f : GameAudioSettings.MusicVolume * 0.6f;
            menu.volume = menuV * master;
            lobby.volume = lobbyV * master;
            fight.volume = fightV * master;
            drums.volume = drumsV * master;
        }
    }
}
