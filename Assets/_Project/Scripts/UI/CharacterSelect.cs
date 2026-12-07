using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Overpowered
{
    /// <summary>
    /// The agent picker: a grid of cards (up to three a row), each with an animated portrait, stats and the three skills.
    /// Opened from the start screen, or with C in the lobby. Click a card to pick it; Esc or a click outside closes.
    /// In the lobby, picking a different agent swaps your character on the spot.
    /// </summary>
    public class CharacterSelect : MonoBehaviour
    {
        [SerializeField] private Texture2D pixelFont;

        private static CharacterSelect instance;
        public static bool IsOpen => instance != null && instance.root != null && instance.root.activeSelf;
        /// <summary>True on the frame Esc closed the picker (so Esc does not also leave the game).</summary>
        public static bool ClosedThisFrame => instance != null && instance.closedFrame == Time.frameCount;

        private GameObject root;
        private int closedFrame = -1;
        private int openedFrame = -1;

        private class Card
        {
            public RectTransform frame;
            public Image frameImage;
            public Image portrait;
            public PixelText picked;
            public AgentCatalog.Agent agent;
        }
        private readonly List<Card> cards = new List<Card>();

        private static readonly Color Gold = new Color(0.95f, 0.85f, 0.35f);
        private static readonly Color Idle = new Color(0.24f, 0.26f, 0.33f);
        private static readonly Color Inner = new Color(0.08f, 0.09f, 0.13f);
        private static readonly Color Muted = new Color(0.62f, 0.66f, 0.74f);

        private void Awake() => instance = this;

        public static void Open()
        {
            if (instance == null) return;
            if (instance.root == null) instance.Build();
            instance.root.SetActive(true);
            instance.root.transform.SetAsLastSibling();
            instance.openedFrame = Time.frameCount;
            AudioManager.PlayUI("ui_click");
        }

        public static void Close()
        {
            if (!IsOpen) return;
            instance.root.SetActive(false);
            instance.closedFrame = Time.frameCount;
        }

        private void Build()
        {
            root = new GameObject("Character Select", typeof(RectTransform));
            var rt = (RectTransform)root.transform;
            rt.SetParent(transform, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var dim = Box("Dim", rt, Vector2.zero, new Vector2(4000f, 2400f), new Color(0.03f, 0.04f, 0.06f, 0.97f));
            dim.anchorMin = dim.anchorMax = new Vector2(0.5f, 0.5f);

            Text("Title", rt, "CHOOSE YOUR AGENT", 9f, PixelText.Anchor.MiddleCenter, new Vector2(0f, 475f), new Vector2(1600f, 100f), Gold);

            // A grid of wide cards: up to three a row, two rows for six agents. It shrinks only if it would not fit.
            int n = AgentCatalog.Count;
            const float cardW = 590f, cardH = 420f, gap = 30f, maxWidth = 1860f, maxHeight = 900f;
            int cols = n <= 3 ? n : Mathf.CeilToInt(n / 2f);
            int rows = Mathf.CeilToInt(n / (float)cols);
            float width = cols * cardW + (cols - 1) * gap, height = rows * cardH + (rows - 1) * gap;
            var grid = new GameObject("Cards", typeof(RectTransform)).GetComponent<RectTransform>();
            grid.SetParent(rt, false);
            grid.anchorMin = grid.anchorMax = new Vector2(0.5f, 0.5f);
            grid.sizeDelta = new Vector2(width, height);
            grid.anchoredPosition = new Vector2(0f, -35f);
            grid.localScale = Vector3.one * Mathf.Min(1f, maxWidth / width, maxHeight / height);
            for (int i = 0; i < n; i++)
            {
                int r = i / cols, c = i % cols;
                int inRow = Mathf.Min(cols, n - r * cols); // a short last row is centered
                float rowWidth = inRow * cardW + (inRow - 1) * gap;
                var pos = new Vector2(-rowWidth / 2f + cardW / 2f + c * (cardW + gap), height / 2f - cardH / 2f - r * (cardH + gap));
                cards.Add(BuildCard(grid, AgentCatalog.Get(i), pos, new Vector2(cardW, cardH)));
            }
        }

        private Card BuildCard(RectTransform parent, AgentCatalog.Agent a, Vector2 pos, Vector2 size)
        {
            var c = new Card { agent = a };
            c.frame = Box(a.displayName, parent, pos, size, Idle);
            c.frameImage = c.frame.GetComponent<Image>();
            var inner = Box("Inner", c.frame, Vector2.zero, size - new Vector2(12f, 12f), Inner);
            float left = -size.x / 2f + 6f; // inner's left edge

            // Top: the portrait on a soft backdrop in the agent's color, with the name, tagline and stats beside it
            var portraitPos = new Vector2(left + 20f + 68f, 120f);
            Box("PortraitBack", inner, portraitPos, new Vector2(136f, 136f), new Color(a.accent.r, a.accent.g, a.accent.b, 0.18f));
            var portrait = Box("Portrait", inner, portraitPos, new Vector2(124f, 124f), Color.white).GetComponent<Image>();
            portrait.sprite = a.idle != null && a.idle.Length > 0 ? a.idle[0] : null;
            portrait.preserveAspect = true;
            c.portrait = portrait;

            float textX = left + 176f, textW = size.x - 12f - 184f;
            Text("Name", inner, a.displayName, 5f, PixelText.Anchor.TopLeft, new Vector2(textX + textW / 2f, 168f), new Vector2(textW, 44f), a.accent);
            Text("Tagline", inner, a.tagline, 2.4f, PixelText.Anchor.TopLeft, new Vector2(textX + textW / 2f, 120f), new Vector2(textW, 28f), Muted);
            Text("Stats", inner, $"HEALTH {a.health:0}  SPEED {a.speed:0.0}", 3f, PixelText.Anchor.TopLeft, new Vector2(textX + textW / 2f, 76f), new Vector2(textW, 28f), Color.white);
            c.picked = Text("Picked", inner, "SELECTED", 2.4f, PixelText.Anchor.MiddleCenter, portraitPos + new Vector2(0f, -56f), new Vector2(136f, 24f), Gold);

            // Bottom: the three skills, one row each
            string[] keys = { "LMB", "RMB", "SPACE" };
            float skillX = left + 100f, skillW = size.x - 12f - 110f;
            for (int s = 0; s < 3; s++)
            {
                float y = 32f - s * 76f;
                var iconBack = Box("IconBack" + s, inner, new Vector2(left + 52f, y - 22f), new Vector2(60f, 60f), new Color(0.16f, 0.17f, 0.22f));
                var icon = Box("Icon" + s, iconBack, Vector2.zero, new Vector2(50f, 50f), Color.white).GetComponent<Image>();
                icon.sprite = a.icons != null && s < a.icons.Length ? a.icons[s] : null;
                icon.preserveAspect = true;
                Text("Skill" + s, inner, $"[#f2d95a]{keys[s]}[/]  {a.skillNames[s]}", 2.8f, PixelText.Anchor.TopLeft, new Vector2(skillX + skillW / 2f, y - 2f), new Vector2(skillW, 24f), Color.white);
                Text("Desc" + s, inner, a.skillText[s], 2.4f, PixelText.Anchor.TopLeft, new Vector2(skillX + skillW / 2f, y - 36f), new Vector2(skillW, 40f), Muted);
            }
            return c;
        }

        private void Update()
        {
            if (!IsOpen) return;

            int selected = CurrentIndex();
            float t = Time.unscaledTime;
            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                bool on = i == selected;
                c.frameImage.color = on ? Gold : Idle;
                c.picked.Text = on ? "SELECTED" : "";
                // The picked agent runs, the others stand
                var frames = on && c.agent.run != null && c.agent.run.Length > 0 ? c.agent.run : c.agent.idle;
                if (frames != null && frames.Length > 0) c.portrait.sprite = frames[(int)(t * (on ? 7f : 3f)) % frames.Length];
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { Close(); return; }
            if (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame && Time.frameCount != openedFrame) { Close(); return; }

            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.isPressed || mouse.rightButton.isPressed)) InputGate.SwallowClick();
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame || Time.frameCount == openedFrame) return;
            Vector2 p = mouse.position.ReadValue();
            for (int i = 0; i < cards.Count; i++)
            {
                if (!RectTransformUtility.RectangleContainsScreenPoint(cards[i].frame, p, null)) continue;
                Pick(i);
                return;
            }
            Close(); // clicked outside the cards
        }

        // In a game the truth is the agent you are playing; on the menu it is the saved choice
        private static int CurrentIndex()
        {
            var local = NetPlayer.Local;
            return local != null ? AgentCatalog.IndexOf(local.AgentId) : AgentCatalog.Selected;
        }

        private void Pick(int index)
        {
            AgentCatalog.Selected = index;
            AudioManager.PlayUI("pickup");
            var nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening && NetPlayer.Local != null && NetPlayer.Local.AgentId != AgentCatalog.Get(index).id)
                NetPlayer.Local.ChooseAgent(index);
            Close();
        }

        private void LateUpdate()
        {
            // A match starting closes the picker (changes are only allowed between rounds)
            var match = MatchManager.Instance;
            if (IsOpen && match != null && match.IsSpawned && (match.State == MatchState.Countdown || match.State == MatchState.Playing)) Close();
        }

        private RectTransform Box(string name, Transform parent, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private PixelText Text(string name, Transform parent, string text, float size, PixelText.Anchor anchor, Vector2 pos, Vector2 box, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            var t = go.AddComponent<PixelText>();
            t.Configure(pixelFont, size, anchor, color, true);
            t.Text = text;
            t.raycastTarget = false;
            return t;
        }
    }
}
