using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Overpowered
{
    /// <summary>
    /// The player's HUD: match status, bag, countdown and winner messages, and the kill feed. Also drives the
    /// spectator camera once you are out. Text is drawn with the pixel font.
    /// </summary>
    public class MatchHud : MonoBehaviour
    {
        [SerializeField] private Texture2D pixelFont;
        [SerializeField] private float feedSeconds = 6f;
        [SerializeField] private int feedLines = 5;

        private PixelText status, message, bagText, feedText, statsText;
        private bool showStats;
        private readonly List<(string text, float until)> feed = new List<(string, float)>();
        private int spectateIndex;
        private MatchState prevState;
        private int prevCount = -1;
        private bool seeded;

        private void Start()
        {
            status = Make("Status", PixelText.Anchor.TopCenter, 4f, new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(1600f, 120f), Color.white);
            message = Make("Message", PixelText.Anchor.MiddleCenter, 8f, new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(1700f, 300f), new Color(1f, 0.9f, 0.4f));
            bagText = Make("Bag", PixelText.Anchor.TopLeft, 5f, new Vector2(0f, 0f), new Vector2(28f, 190f), new Vector2(900f, 190f), Color.white);
            feedText = Make("Feed", PixelText.Anchor.TopRight, 3.5f, new Vector2(1f, 1f), new Vector2(-28f, -22f), new Vector2(1100f, 260f), Color.white);
            statsText = Make("Stats", PixelText.Anchor.TopLeft, 3f, new Vector2(0f, 1f), new Vector2(28f, -70f), new Vector2(1300f, 400f), Color.white);
            bagText.GetComponent<RectTransform>().pivot = new Vector2(0f, 0f);
            MatchManager.Eliminated += OnEliminated;
        }

        private void OnDestroy() => MatchManager.Eliminated -= OnEliminated;

        private PixelText Make(string name, PixelText.Anchor anchor, float size, Vector2 anchorPoint, Vector2 pos, Vector2 box, Color color)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(transform, false);
            rt.anchorMin = rt.anchorMax = anchorPoint;
            rt.pivot = anchorPoint;
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            var t = rt.gameObject.AddComponent<PixelText>();
            t.Configure(pixelFont, size, anchor, color, true);
            t.raycastTarget = false;
            return t;
        }

        private void OnEliminated(ulong victim, ulong attacker)
        {
            string line = attacker == Health.NoAttacker ? $"{MatchManager.ColoredName(victim)} DIED" : $"{MatchManager.ColoredName(attacker)} ELIMINATED {MatchManager.ColoredName(victim)}";
            feed.Add((line, Time.time + feedSeconds));
            AudioManager.PlayUI("elimination", 0.7f);
            if (feed.Count > feedLines) feed.RemoveAt(0);
        }

        private void Update()
        {
            var nm = NetworkManager.Singleton;
            var match = MatchManager.Instance;
            if (nm == null || !nm.IsListening || match == null || !match.IsSpawned)
            {
                status.Text = message.Text = bagText.Text = feedText.Text = statsText.Text = "";
                seeded = false;
                return;
            }

            if (Keyboard.current != null && Keyboard.current.oKey.wasPressedThisFrame) OutlineSettings.Toggle();

            if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame) GameAudioSettings.Muted = !GameAudioSettings.Muted;

            if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame) showStats = !showStats;

            var local = NetPlayer.Local;
            bool amDead = local != null && local.GetComponent<Health>().IsDead;
            bool host = nm.IsServer;

            // Sounds for the match flow (not on the first frame, so joining mid-match is quiet)
            if (!seeded) { prevState = match.State; seeded = true; }
            if (match.State != prevState)
            {
                if (match.State == MatchState.Playing) AudioManager.PlayUI("go");
                else if (match.State == MatchState.Ended)
                    AudioManager.PlayUI(local != null && match.Winner == local.OwnerClientId ? "win" : "lose");
                prevState = match.State;
            }
            if (match.State == MatchState.Countdown)
            {
                int count = Mathf.CeilToInt(match.CountdownLeft);
                if (count != prevCount && count > 0) AudioManager.PlayUI("tick");
                prevCount = count;
            }

            // Enter starts a match (host only)
            if (host && !CharacterSelect.IsOpen && Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame && match.State != MatchState.Countdown) match.StartMatch();
            if (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame && !CharacterSelect.IsOpen
                && (match.State == MatchState.Lobby || match.State == MatchState.Ended)) CharacterSelect.Open();

            switch (match.State)
            {
                case MatchState.Lobby when NetBootstrap.IsSolo:
                    status.Text = "SOLO PRACTICE   C: CHANGE AGENT   TAB: STATS   ESC: MENU";
                    message.Text = "";
                    break;
                case MatchState.Lobby:
                    status.Text = $"LOBBY  -  {match.PlayerCount} PLAYER" + (match.PlayerCount == 1 ? "" : "S") + "   C: CHANGE AGENT   TAB: STATS";
                    message.Text = match.PlayerCount < MatchManager.MinPlayers
                        ? "WAITING FOR PLAYERS"
                        : host ? "PRESS ENTER TO START" : "WAITING FOR THE HOST";
                    break;
                case MatchState.Countdown:
                    status.Text = "GET READY";
                    message.Text = Mathf.CeilToInt(match.CountdownLeft).ToString();
                    break;
                case MatchState.Playing:
                    status.Text = $"ALIVE: {match.Alive}";
                    message.Text = amDead ? (local.JoinedLate ? "MATCH IN PROGRESS\nYOU JOIN THE NEXT ROUND\nCLICK TO CHANGE WHO YOU WATCH" : "YOU ARE OUT\nCLICK TO CHANGE WHO YOU WATCH") : "";
                    break;
                case MatchState.Ended:
                    status.Text = "MATCH OVER   C: CHANGE AGENT   TAB: STATS";
                    string who = match.Winner == Health.NoAttacker ? "NOBODY WINS" : (local != null && match.Winner == local.OwnerClientId ? "YOU WIN!" : MatchManager.ColoredName(match.Winner) + " WINS!");
                    message.Text = who + "\n" + (host ? "ENTER TO PLAY AGAIN" : "WAITING FOR THE HOST");
                    break;
            }

            // Stats panel (Tab): the agent's numbers, read live from its skills
            var stats = local != null ? local.GetComponent<IStatsInfo>() : null;
            statsText.Text = showStats && stats != null ? stats.StatsText : "";

            // Agent panel (bottom left): live skill state for testing, so only in the Editor and development builds
            if (local != null && !amDead && (Application.isEditor || Debug.isDebugBuild))
            {
                var info = local.GetComponent<IHudInfo>();
                bagText.Text = info != null ? info.HudText : "";
            }
            else bagText.Text = "";

            // Kill feed
            feed.RemoveAll(f => Time.time > f.until);
            var sb = new System.Text.StringBuilder();
            foreach (var f in feed) sb.AppendLine(f.text);
            feedText.Text = sb.ToString().TrimEnd();

            UpdateCamera(match, local, amDead);
        }

        // Out of the match: follow someone still alive. Click to switch.
        private void UpdateCamera(MatchManager match, NetPlayer local, bool amDead)
        {
            if (CameraRig.Instance == null || local == null) return;
            if (!amDead || match.State != MatchState.Playing) { CameraRig.Instance.SetTarget(local.transform); return; }

            var living = new List<NetPlayer>();
            foreach (var p in NetPlayer.All) if (p != local && !p.GetComponent<Health>().IsDead) living.Add(p);
            if (living.Count == 0) return;

            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) spectateIndex++;
            spectateIndex = ((spectateIndex % living.Count) + living.Count) % living.Count;
            CameraRig.Instance.SetTarget(living[spectateIndex].transform);
        }
    }
}
